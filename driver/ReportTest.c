#include <assert.h>
#include <string.h>
#include "Report.h"

int main(void)
{
    unsigned char input[13] = {4, 0x33,0, 9,0, 0x33,1, 0x34,0, 0,0, 15,0};
    unsigned char expected[12] = {9,0, 0x33,1, 15,0};
    unsigned char out[12];
    unsigned long long mask = (1ULL << 0x33) | (1ULL << 0x34);
    assert(SplitKeys(input, mask, out) == mask);
    assert(memcmp(out, expected, sizeof(out)) == 0);
    assert(SplitKeys(input, 0, out) == 0);
    memset(input + 1, 0, 12);
    input[11] = 0x33;
    assert(SplitKeys(input, mask, out) == (1ULL << 0x33));
    memset(expected, 0, 12);
    assert(memcmp(out, expected, sizeof(out)) == 0);
    input[11] = 0;
    assert(SplitKeys(input, mask, out) == 0);
    assert(memcmp(out, expected, sizeof(out)) == 0);
    return 0;
}
