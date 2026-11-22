/* Small independent probe for the CASC storages this project produces.
 *
 *   casc_probe <game dir> [mask]        - open a storage and list a mask (as before)
 *   casc_probe --compare <A> <B>        - open two build files/storages and compare the same files
 *                                         byte-for-byte (used to validate the local store against the
 *                                         CDN "versions" layout before ever launching the game)
 *
 * Build:
 *   cc -O1 -I server/external/CascLib/src server/tools/casc_probe.c \
 *      -L tools/casclib-cache -lcasc -Wl,-rpath,$PWD/tools/casclib-cache -o tools/casclib-cache/casc_probe
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "CascLib.h"

#define MAX_PICK 4

static HANDLE open_storage(const char *path)
{
    HANDLE storage = NULL;

    if (!CascOpenStorage(path, 0xFFFFFFFF, &storage))
    {
        fprintf(stderr, "CascOpenStorage(%s) failed: %u\n", path, GetCascError());
        return NULL;
    }

    CASC_STORAGE_PRODUCT product;
    if (CascGetStorageInfo(storage, CascStorageProduct, &product, sizeof(product), NULL))
        printf("%s: product %s build %u\n", path, product.szCodeName, product.BuildNumber);
    return storage;
}

static int list_mask(HANDLE storage, const char *mask)
{
    CASC_FIND_DATA findData;
    HANDLE find = CascFindFirstFile(storage, mask, &findData, NULL);
    if (find == INVALID_HANDLE_VALUE)
    {
        fprintf(stderr, "CascFindFirstFile(%s) failed: %u\n", mask, GetCascError());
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
    return 0;
}

/* Reads a whole file; returns malloc'ed buffer or NULL. */
static unsigned char *read_file(HANDLE storage, const char *name, unsigned long long *size)
{
    HANDLE file;
    unsigned char *buffer;
    DWORD read = 0;

    if (!CascOpenFile(storage, name, 0, 0, &file))
    {
        fprintf(stderr, "  CascOpenFile(%s) failed: %u\n", name, GetCascError());
        return NULL;
    }
    if (!CascGetFileSize64(file, size))
    {
        fprintf(stderr, "  CascGetFileSize64(%s) failed: %u\n", name, GetCascError());
        CascCloseFile(file);
        return NULL;
    }

    buffer = (unsigned char *)malloc((size_t)*size);
    if (buffer == NULL || !CascReadFile(file, buffer, (DWORD)*size, &read) || read != *size)
    {
        fprintf(stderr, "  read of %s failed (%u of %llu)\n", name, read, *size);
        free(buffer);
        CascCloseFile(file);
        return NULL;
    }

    CascCloseFile(file);
    return buffer;
}

/* Collects a few deterministic file names from the storage, CoreTOC first. */
static int pick_names(HANDLE storage, char names[MAX_PICK][MAX_PATH], int *count)
{
    static const int wanted[] = { 0, 1000, 77777, 150000 };
    CASC_FIND_DATA findData;
    HANDLE find;
    int index = 0, picked = 0, i;

    strcpy(names[picked++], "Base\\CoreTOC.dat");

    find = CascFindFirstFile(storage, "Base\\*", &findData, NULL);
    if (find == INVALID_HANDLE_VALUE)
    {
        fprintf(stderr, "CascFindFirstFile(Base\\*) failed: %u\n", GetCascError());
        return 1;
    }

    do
    {
        for (i = 0; i < (int)(sizeof(wanted) / sizeof(wanted[0])); i++)
        {
            if (index == wanted[i] && picked < MAX_PICK)
            {
                strncpy(names[picked], findData.szFileName, MAX_PATH - 1);
                names[picked][MAX_PATH - 1] = 0;
                picked++;
            }
        }
        index++;
    } while (CascFindNextFile(find, &findData));
    CascFindClose(find);

    *count = picked;
    return 0;
}

static int compare(const char *leftPath, const char *rightPath)
{
    char names[MAX_PICK][MAX_PATH];
    int count = 0, failures = 0, i;
    HANDLE left, right;

    left = open_storage(leftPath);
    right = open_storage(rightPath);
    if (left == NULL || right == NULL)
        return 1;

    if (pick_names(left, names, &count) != 0)
        return 1;

    printf("\ncomparing %d files byte-for-byte\n", count);
    for (i = 0; i < count; i++)
    {
        unsigned long long leftSize = 0, rightSize = 0;
        unsigned char *leftData = read_file(left, names[i], &leftSize);
        unsigned char *rightData = read_file(right, names[i], &rightSize);

        if (leftData == NULL || rightData == NULL)
        {
            printf("  ❌ %-60s could not be read from both storages\n", names[i]);
            failures++;
        }
        else if (leftSize != rightSize)
        {
            printf("  ❌ %-60s %llu vs %llu bytes\n", names[i], leftSize, rightSize);
            failures++;
        }
        else if (memcmp(leftData, rightData, (size_t)leftSize) != 0)
        {
            printf("  ❌ %-60s %llu bytes differ\n", names[i], leftSize);
            failures++;
        }
        else
        {
            printf("  ✅ %-60s %llu bytes identical\n", names[i], leftSize);
        }

        free(leftData);
        free(rightData);
    }

    CascCloseStorage(left);
    CascCloseStorage(right);

    printf(failures == 0 ? "\ncompare: PASS\n" : "\ncompare: %d FAILURE(S)\n", failures);
    return failures == 0 ? 0 : 1;
}

static int dump(const char *storagePath, const char *name, const char *outPath)
{
    HANDLE storage = open_storage(storagePath), file;
    unsigned long long size = 0;
    unsigned char *data;
    FILE *fp;
    DWORD read = 0;

    if (storage == NULL)
        return 1;
    if (!CascOpenFile(storage, name, 0, 0, &file))
    {
        fprintf(stderr, "CascOpenFile(%s) failed: %u\n", name, GetCascError());
        return 1;
    }
    CascGetFileSize64(file, &size);
    data = (unsigned char *)malloc((size_t)size);
    if (data == NULL || !CascReadFile(file, data, (DWORD)size, &read) || read != size)
    {
        fprintf(stderr, "read failed\n");
        return 1;
    }
    fp = fopen(outPath, "wb");
    fwrite(data, 1, (size_t)size, fp);
    fclose(fp);
    printf("%s: %s -> %s (%llu bytes)\n", storagePath, name, outPath, (unsigned long long)size);
    CascCloseFile(file);
    CascCloseStorage(storage);
    free(data);
    return 0;
}

int main(int argc, char **argv)
{
    const char *mask = argc > 2 ? argv[2] : "Base\\*";
    HANDLE storage;
    int failures = 0, rc = 0;

    if (argc >= 5 && strcmp(argv[1], "--dump") == 0)
        return dump(argv[2], argv[3], argv[4]);

    if (argc >= 4 && strcmp(argv[1], "--compare") == 0)
        return compare(argv[2], argv[3]);

    if (argc < 2)
    {
        fprintf(stderr, "usage: %s <game dir|build file> [mask]\n       %s --compare <A> <B>\n",
            argv[0], argv[0]);
        return 2;
    }

    storage = open_storage(argv[1]);
    if (storage == NULL)
        return 1;

    if (list_mask(storage, mask) != 0)
        failures++;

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
        unsigned char header[4] = { 0 };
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
