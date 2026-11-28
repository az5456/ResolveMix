// One report from the USB vendor collection. Caller commits the candidate
// only after it has room to deliver the corresponding keyboard transition.
static unsigned long long SplitKeys(const unsigned char report[13],
                                    unsigned long long mask, unsigned char nativeKeys[12])
{
    unsigned long long held = 0;
    unsigned i, used = 0;
    for (i = 1; i < 13; i += 2) {
        unsigned key = report[i] | ((unsigned)report[i+1] << 8);
        if (key && key < 64 && (mask & (1ULL << key)))
            held |= 1ULL << key;
        else if (key) {
            nativeKeys[used++] = report[i];
            nativeKeys[used++] = report[i+1];
        }
    }
    while (used < 12) nativeKeys[used++] = 0;
    return held;
}
