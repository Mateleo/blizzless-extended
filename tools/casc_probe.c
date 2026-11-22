/* Small independent probe for the CASC storage the server reads: proves the CDN install opens
 * through CascLib and that the backslash masks the server uses work on Linux.
 *   cc -I external/CascLib/src tools/casc_probe.c -L tools/casclib-cache -lcasc -Wl,-rpath,$PWD/tools/casclib-cache -o tools/casclib-cache/casc_probe
 *   tools/casclib-cache/casc_probe game
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "CascLib.h"

int main(int argc, char **argv)
{
    if (argc < 2)
    {
        fprintf(stderr, "usage: %s <game dir> [mask]\n", argv[0]);
        return 2;
    }

    const char *mask = argc > 2 ? argv[2] : "Base\\*";
    HANDLE storage;
    if (!CascOpenStorage(argv[1], 0xFFFFFFFF, &storage))
    {
        fprintf(stderr, "CascOpenStorage(%s) failed: %u\n", argv[1], GetCascError());
        return 1;
    }

    CASC_STORAGE_PRODUCT product;
    if (CascGetStorageInfo(storage, CascStorageProduct, &product, sizeof(product), NULL))
        printf("product: %s build %u\n", product.szCodeName, product.BuildNumber);

    CASC_FIND_DATA findData;
    HANDLE find = CascFindFirstFile(storage, mask, &findData, NULL);
    if (find == INVALID_HANDLE_VALUE)
    {
        fprintf(stderr, "CascFindFirstFile(%s) failed: %u\n", mask, GetCascError());
        CascCloseStorage(storage);
        return 1;
    }

    unsigned long long total = 0;
    int count = 0;
    do
    {
        total += findData.FileSize;
        if (count < 5)
            printf("  %-60s %llu bytes\n", findData.szFileName, (unsigned long long)findData.FileSize);
        count++;
    } while (CascFindNextFile(find, &findData));
    CascFindClose(find);

    printf("%s: %d files, %llu bytes\n", mask, count, total);

    int failures = 0;
    const char *core = "Base\\CoreTOC.dat";
    HANDLE file;
    if (!CascOpenFile(storage, core, 0, 0, &file))
    {
        fprintf(stderr, "CascOpenFile(%s) failed: %u\n", core, GetCascError());
        failures++;
    }
    else
    {
        ULONGLONG size = 0;
        unsigned char header[4] = {0};
        DWORD read = 0;
        if (!CascGetFileSize64(file, &size) || !CascReadFile(file, header, sizeof(header), &read))
            failures++;
        else
            printf("%s: %llu bytes, magic %02x %02x %02x %02x\n", core, (unsigned long long)size,
                header[0], header[1], header[2], header[3]);
        CascCloseFile(file);
    }

    CascCloseStorage(storage);
    return failures == 0 ? 0 : 1;
}
