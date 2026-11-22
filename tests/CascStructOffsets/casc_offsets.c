/* Ground truth for the CASC_FIND_DATA layout the .NET side mirrors.
 * Build: cc -I server/external/CascLib/src casc_offsets.c -o casc_offsets
 * Prints offsetof()/sizeof for the fields CascStorage.cs reads. MAX_PATH differs per platform
 * (260 on Windows, 1024 in CascLib's Linux port), which is exactly the bug this guards. */
#include <stddef.h>
#include <stdio.h>

#include "CascLib.h"

int main(void)
{
    printf("MAX_PATH=%d\n", MAX_PATH);
    printf("sizeof=%zu\n", sizeof(CASC_FIND_DATA));
    printf("szFileName=%zu\n", offsetof(CASC_FIND_DATA, szFileName));
    printf("CKey=%zu\n", offsetof(CASC_FIND_DATA, CKey));
    printf("EKey=%zu\n", offsetof(CASC_FIND_DATA, EKey));
    printf("TagBitMask=%zu\n", offsetof(CASC_FIND_DATA, TagBitMask));
    printf("FileSize=%zu\n", offsetof(CASC_FIND_DATA, FileSize));
    printf("szPlainName=%zu\n", offsetof(CASC_FIND_DATA, szPlainName));
    printf("dwFileDataId=%zu\n", offsetof(CASC_FIND_DATA, dwFileDataId));
    printf("NameType=%zu\n", offsetof(CASC_FIND_DATA, NameType));
    return 0;
}
