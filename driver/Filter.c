#include <ntifs.h>
#include <wdf.h>
#include "Report.h"

#define MIX_EXCHANGE CTL_CODE(FILE_DEVICE_UNKNOWN,0x801,METHOD_BUFFERED,FILE_READ_ACCESS|FILE_WRITE_ACCESS)
#define CAPACITY 128
typedef struct { ULONG Version, Pid; ULONGLONG Mask; } CONFIG;
typedef struct { ULONG Reports, Count; ULONGLONG States[CAPACITY]; } BATCH;
typedef struct {
    KSPIN_LOCK Lock;
    ULONG Pid, Reports, Count;
    ULONGLONG Mask, Last, Deadline, States[CAPACITY];
    BOOLEAN Lost, Offline;
} MIX;
WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(MIX, Mix)
typedef struct { WDFDEVICE Control; } FILTER;
WDF_DECLARE_CONTEXT_TYPE_WITH_NAME(FILTER, Filter)
DRIVER_INITIALIZE DriverEntry;
EVT_WDF_DRIVER_DEVICE_ADD AddDevice;
EVT_WDF_IO_QUEUE_IO_READ FilterRead;
EVT_WDF_REQUEST_COMPLETION_ROUTINE ReadComplete;
EVT_WDF_IO_QUEUE_IO_DEVICE_CONTROL Exchange;
EVT_WDF_FILE_CLEANUP ClientCleanup;
EVT_WDF_OBJECT_CONTEXT_CLEANUP FilterCleanup;
EVT_WDF_OBJECT_CONTEXT_DESTROY FilterDestroy;

static void Reset(MIX *s)
{
    s->Pid = s->Count = s->Reports = 0;
    s->Last = s->Mask = s->Deadline = 0;
    s->Lost = FALSE;
}

void ClientCleanup(WDFFILEOBJECT file)
{
    MIX *s = Mix(WdfFileObjectGetDevice(file));
    KIRQL irql;
    KeAcquireSpinLock(&s->Lock, &irql);
    Reset(s);
    KeReleaseSpinLock(&s->Lock, irql);
}

void Exchange(WDFQUEUE queue, WDFREQUEST req, size_t outLen, size_t inLen, ULONG code)
{
    CONFIG *input, cfg;
    BATCH *out;
    NTSTATUS status;
    size_t size = 0;
    MIX *s = Mix(WdfIoQueueGetDevice(queue));
    if (code != MIX_EXCHANGE || inLen != sizeof(CONFIG) || outLen < sizeof(BATCH)) {
        WdfRequestComplete(req, STATUS_INVALID_PARAMETER);
        return;
    }
    status = WdfRequestRetrieveInputBuffer(req, sizeof(CONFIG), (PVOID*)&input, NULL);
    if (!NT_SUCCESS(status)) {
        WdfRequestComplete(req, status);
        return;
    }
    cfg = *input; // METHOD_BUFFERED shares the input and output storage.
    status = WdfRequestRetrieveOutputBuffer(req, sizeof(BATCH), (PVOID*)&out, NULL);
    if (NT_SUCCESS(status)) {
        KIRQL irql;
        KeAcquireSpinLock(&s->Lock, &irql);
        if (s->Offline)
            status = STATUS_DEVICE_NOT_CONNECTED;
        else if (cfg.Version != 1 || !cfg.Pid ||
            (s->Pid && (s->Pid != cfg.Pid || s->Mask != cfg.Mask)))
            status = STATUS_INVALID_PARAMETER;
        else if (s->Lost || (s->Pid && KeQueryInterruptTime() >= s->Deadline))
            status = STATUS_IO_TIMEOUT;
        else {
            s->Pid = cfg.Pid;
            s->Mask = cfg.Mask;
            s->Deadline = KeQueryInterruptTime() + 20000000ULL;
            out->Reports = s->Reports;
            out->Count = s->Count;
            size = FIELD_OFFSET(BATCH, States) + sizeof(ULONGLONG) * s->Count;
            RtlCopyMemory(out->States, s->States, sizeof(ULONGLONG) * s->Count);
            s->Count = 0;
        }
        KeReleaseSpinLock(&s->Lock, irql);
    }
    WdfRequestCompleteWithInformation(req, status, size);
}

void ReadComplete(WDFREQUEST req, WDFIOTARGET target,
                  PWDF_REQUEST_COMPLETION_PARAMS result, WDFCONTEXT context)
{
    WDFDEVICE control = Filter(WdfIoTargetGetDevice(target))->Control;
    ULONG pid = (ULONG)(ULONG_PTR)context;
    UCHAR *b;
    if (control && NT_SUCCESS(result->IoStatus.Status) && result->IoStatus.Information == 13 &&
        NT_SUCCESS(WdfRequestRetrieveOutputBuffer(req, 13, (PVOID*)&b, NULL)) && b[0] == 4) {
        MIX *s = Mix(control);
        KIRQL irql;
        KeAcquireSpinLock(&s->Lock, &irql);
        if (!s->Offline && pid && s->Pid == pid && !s->Lost && KeQueryInterruptTime() < s->Deadline) {
            UCHAR nativeKeys[12];
            ULONGLONG held = SplitKeys(b, s->Mask, nativeKeys);
            ++s->Reports;
            if (held != s->Last) {
                if (s->Count == CAPACITY) s->Lost = TRUE;
                else s->States[s->Count++] = held;
                s->Last = held;
            }
            if (held && !s->Lost) RtlCopyMemory(b+1, nativeKeys, sizeof(nativeKeys));
        }
        KeReleaseSpinLock(&s->Lock, irql);
    }
    WdfRequestCompleteWithInformation(req, result->IoStatus.Status, result->IoStatus.Information);
}

void FilterRead(WDFQUEUE queue, WDFREQUEST req, size_t length)
{
    ULONG pid = IoGetRequestorProcessId(WdfRequestWdmGetIrp(req));
    UNREFERENCED_PARAMETER(length);
    WdfRequestFormatRequestUsingCurrentType(req);
    WdfRequestSetCompletionRoutine(req, ReadComplete, (PVOID)(ULONG_PTR)pid);
    if (!WdfRequestSend(req, WdfDeviceGetIoTarget(WdfIoQueueGetDevice(queue)), NULL))
        WdfRequestComplete(req, WdfRequestGetStatus(req));
}

void FilterCleanup(WDFOBJECT object)
{
    WDFDEVICE control = Filter(object)->Control;
    if (control) {
        MIX *state = Mix(control);
        KIRQL irql;
        KeAcquireSpinLock(&state->Lock, &irql);
        state->Offline = TRUE;
        KeReleaseSpinLock(&state->Lock, irql);
        WdfObjectDelete(control);
    }
}

void FilterDestroy(WDFOBJECT object)
{
    WDFDEVICE control = Filter(object)->Control;
    if (control) WdfObjectDereference(control);
}

static NTSTATUS AddControl(WDFDRIVER driver, WDFDEVICE parent)
{
    DECLARE_CONST_UNICODE_STRING(name, L"\\Device\\ResolveSpeedEditorMix0");
    DECLARE_CONST_UNICODE_STRING(link, L"\\DosDevices\\Global\\ResolveSpeedEditorMix0");
    DECLARE_CONST_UNICODE_STRING(acl, L"D:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GRGW;;;IU)");
    WDF_FILEOBJECT_CONFIG files;
    WDF_OBJECT_ATTRIBUTES attr;
    WDF_IO_QUEUE_CONFIG queue;
    WDFDEVICE control = NULL;
    PWDFDEVICE_INIT init = WdfControlDeviceInitAllocate(driver, &acl);
    NTSTATUS status;
    if (!init) return STATUS_INSUFFICIENT_RESOURCES;
    WdfDeviceInitSetCharacteristics(init, FILE_DEVICE_SECURE_OPEN, TRUE);
    status = WdfDeviceInitAssignName(init, &name);
    if (NT_SUCCESS(status)) {
        WdfDeviceInitSetExclusive(init, TRUE);
        WDF_FILEOBJECT_CONFIG_INIT(&files, WDF_NO_EVENT_CALLBACK, WDF_NO_EVENT_CALLBACK, ClientCleanup);
        WdfDeviceInitSetFileObjectConfig(init, &files, WDF_NO_OBJECT_ATTRIBUTES);
        WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&attr, MIX);
        status = WdfDeviceCreate(&init, &attr, &control);
    }
    if (NT_SUCCESS(status)) {
        KeInitializeSpinLock(&Mix(control)->Lock);
        WDF_IO_QUEUE_CONFIG_INIT_DEFAULT_QUEUE(&queue, WdfIoQueueDispatchSequential);
        queue.PowerManaged = WdfFalse;
        queue.EvtIoDeviceControl = Exchange;
        status = WdfIoQueueCreate(control, &queue, WDF_NO_OBJECT_ATTRIBUTES, NULL);
    }
    if (NT_SUCCESS(status)) status = WdfDeviceCreateSymbolicLink(control, &link);
    if (NT_SUCCESS(status)) {
        // Read completions can reference the control context until filter destruction.
        WdfObjectReference(control);
        Filter(parent)->Control = control;
        WdfControlFinishInitializing(control);
    } else {
        if (control) WdfObjectDelete(control);
        if (init) WdfDeviceInitFree(init);
    }
    return status;
}

NTSTATUS AddDevice(WDFDRIVER driver, PWDFDEVICE_INIT init)
{
    WDFDEVICE device;
    WDFQUEUE reads;
    WDF_OBJECT_ATTRIBUTES attr;
    WDF_IO_QUEUE_CONFIG queue;
    NTSTATUS status;
    WdfFdoInitSetFilter(init);
    WDF_OBJECT_ATTRIBUTES_INIT_CONTEXT_TYPE(&attr, FILTER);
    attr.EvtCleanupCallback = FilterCleanup;
    attr.EvtDestroyCallback = FilterDestroy;
    status = WdfDeviceCreate(&init, &attr, &device);
    if (!NT_SUCCESS(status)) return status;
    WDF_IO_QUEUE_CONFIG_INIT(&queue, WdfIoQueueDispatchParallel);
    queue.PowerManaged = WdfFalse;
    queue.EvtIoRead = FilterRead;
    status = WdfIoQueueCreate(device, &queue, WDF_NO_OBJECT_ATTRIBUTES, &reads);
    if (NT_SUCCESS(status)) status = WdfDeviceConfigureRequestDispatching(device, reads, WdfRequestTypeRead);
    if (NT_SUCCESS(status)) {
        NTSTATUS controlStatus = AddControl(driver, device);
        if (!NT_SUCCESS(controlStatus))
            DbgPrintEx(DPFLTR_IHVDRIVER_ID, DPFLTR_ERROR_LEVEL,
                       "ResolveMix: control device creation failed (0x%08X)\n", (ULONG)controlStatus);
    }
    return status;
}

NTSTATUS DriverEntry(PDRIVER_OBJECT object, PUNICODE_STRING path)
{
    WDF_DRIVER_CONFIG cfg;
    WDF_DRIVER_CONFIG_INIT(&cfg, AddDevice);
    return WdfDriverCreate(object, path, WDF_NO_OBJECT_ATTRIBUTES, &cfg, WDF_NO_HANDLE);
}
