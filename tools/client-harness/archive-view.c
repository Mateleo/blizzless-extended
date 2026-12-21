// TACT requests writable handles even for immutable archives. Present only
// data.NNN entries. The source descriptors are always read-only.
#define FUSE_USE_VERSION 31
#include <fuse3/fuse.h>
#include <fcntl.h>
#include <errno.h>
#include <unistd.h>
#include <string.h>
#include <dirent.h>

static int source;
static int archive(const char *name) {
    return !strncmp(name, "data.", 5) && strlen(name) == 8 &&
           strspn(name + 5, "0123456789") == 3;
}
static int attributes(const char *path, struct stat *st, struct fuse_file_info *fi) {
    if (!strcmp(path, "/")) return fstat(source, st) ? -errno : 0;
    if (!archive(path + 1)) return -ENOENT;
    if (fstatat(source, path + 1, st, AT_SYMLINK_NOFOLLOW)) return -errno;
    if (!S_ISREG(st->st_mode)) return -ENOENT;
    st->st_mode = S_IFREG | 0600;
    return 0;
}
static int open_archive(const char *path, struct fuse_file_info *fi) {
    if (!archive(path + 1)) return -ENOENT;
    int fd = openat(source, path + 1, O_RDONLY | O_NOFOLLOW);
    if (fd < 0) return -errno;
    fi->fh = fd;
    return 0;
}
static int read_archive(const char *path, char *buf, size_t size, off_t off, struct fuse_file_info *fi) {
    ssize_t n = pread(fi->fh, buf, size, off);
    return n < 0 ? -errno : (int)n;
}
static int release(const char *path, struct fuse_file_info *fi) {
    close(fi->fh);
    return 0;
}
int main(int argc, char **argv) {
    if (argc != 3) return 2;
    source = open(argv[1], O_RDONLY | O_DIRECTORY);
    if (source < 0) return 1;
    struct fuse_operations ops = { .getattr=attributes, .open=open_archive, .read=read_archive, .release=release };
    char *args[] = {argv[0], argv[2], NULL};
    return fuse_main(2, args, &ops, NULL);
}
