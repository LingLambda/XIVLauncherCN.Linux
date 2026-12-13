/*
 * Minimal POSIX implementation of the Win32 subset used by upstream xdelta_bridge.c.
 * Deliberately does NOT define _WIN32: xdelta3 must take its POSIX code paths.
 */
#ifndef XLCN_COMPAT_WINDOWS_H
#define XLCN_COMPAT_WINDOWS_H

#include <errno.h>
#include <fcntl.h>
#include <pthread.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>
#include <wchar.h>

/* ---- Types ---------------------------------------------------------------- */

typedef intptr_t      HANDLE; /* file descriptor */
typedef uint32_t      DWORD;
typedef uint32_t      ULONG;
typedef int           BOOL;
typedef unsigned char* PUCHAR;
typedef void*         PVOID;
typedef int64_t       LONGLONG;

typedef struct { int64_t QuadPart; } LARGE_INTEGER;
typedef struct { LARGE_INTEGER AllocationSize; } FILE_ALLOCATION_INFO;
typedef enum { FileAllocationInfo = 5 } FILE_INFO_BY_HANDLE_CLASS;

#define INVALID_HANDLE_VALUE ((HANDLE)-1)
#define TRUE  1
#define FALSE 0
#define CALLBACK

/* __declspec(thread) -> __thread */
#define __declspec(x) __xl_declspec_##x
#define __xl_declspec_thread __thread

/* ---- One-time initialization ---------------------------------------------- */

typedef struct {
    pthread_mutex_t m;
    int done;
} INIT_ONCE, *PINIT_ONCE;

#define INIT_ONCE_STATIC_INIT { PTHREAD_MUTEX_INITIALIZER, 0 }

typedef BOOL (CALLBACK *PINIT_ONCE_FN)(PINIT_ONCE once, PVOID parameter, PVOID* context);

static inline BOOL InitOnceExecuteOnce(PINIT_ONCE once, PINIT_ONCE_FN fn, PVOID parameter, PVOID* context)
{
    BOOL ok = TRUE;

    pthread_mutex_lock(&once->m);
    if (!once->done) {
        ok = fn(once, parameter, context);
        once->done = ok != FALSE;
    }
    pthread_mutex_unlock(&once->m);

    return ok;
}

/* ---- Secure CRT string functions ------------------------------------------ */

#define _TRUNCATE ((size_t)-1)

static inline int strncpy_s(char* dst, size_t size, const char* src, size_t count)
{
    size_t length = strlen(src);

    if (dst == NULL || size == 0) {
        return EINVAL;
    }

    if (count != _TRUNCATE) {
        if (length > count) {
            length = count;
        }

        if (length >= size) {
            dst[0] = '\0';
            return ERANGE;
        }
    } else if (length >= size) {
        length = size - 1;
    }

    memcpy(dst, src, length);
    dst[length] = '\0';
    return 0;
}

static inline int strcpy_s(char* dst, size_t size, const char* src)
{
    if (dst == NULL || size == 0) {
        return EINVAL;
    }

    if (strlen(src) >= size) {
        dst[0] = '\0';
        return ERANGE;
    }

    strcpy(dst, src);
    return 0;
}

/* ---- UTF-8 <-> wchar_t (UTF-32 on Linux) ---------------------------------- */

#define CP_UTF8 65001
#define MB_ERR_INVALID_CHARS 0x00000008

/*
 * Strict UTF-8 -> UTF-32. Only the NUL-terminated form (length == -1) is supported.
 * Returns the number of wchar_t written/required including the terminator, or 0 on
 * invalid input (overlong, surrogate, > U+10FFFF, truncated) or a too-small buffer.
 */
static inline int MultiByteToWideChar(unsigned code_page, DWORD flags, const char* src, int length, wchar_t* dst, int dst_length)
{
    const unsigned char* p = (const unsigned char*)src;
    int count = 0;

    (void)flags;

    if (code_page != CP_UTF8 || src == NULL || length != -1) {
        errno = EINVAL;
        return 0;
    }

    for (;;) {
        uint32_t cp;
        uint32_t min;
        int extra;
        int i;

        if (p[0] < 0x80) {
            cp = p[0];
            extra = 0;
            min = 0;
        } else if ((p[0] & 0xE0) == 0xC0) {
            cp = p[0] & 0x1F;
            extra = 1;
            min = 0x80;
        } else if ((p[0] & 0xF0) == 0xE0) {
            cp = p[0] & 0x0F;
            extra = 2;
            min = 0x800;
        } else if ((p[0] & 0xF8) == 0xF0) {
            cp = p[0] & 0x07;
            extra = 3;
            min = 0x10000;
        } else {
            errno = EILSEQ;
            return 0;
        }

        for (i = 1; i <= extra; i++) {
            if ((p[i] & 0xC0) != 0x80) { /* also catches the terminator */
                errno = EILSEQ;
                return 0;
            }
            cp = (cp << 6) | (p[i] & 0x3F);
        }

        if (cp < min || cp > 0x10FFFF || (cp >= 0xD800 && cp <= 0xDFFF)) {
            errno = EILSEQ;
            return 0;
        }

        if (dst != NULL) {
            if (count >= dst_length) {
                errno = ENOBUFS;
                return 0;
            }
            dst[count] = (wchar_t)cp;
        }

        count++;

        if (cp == 0) {
            return count;
        }

        p += extra + 1;
    }
}

/* Inverse of the above for paths it produced; returns a malloc'd string or NULL. */
static inline char* xlcn_wide_to_utf8(const wchar_t* src)
{
    size_t length = wcslen(src);
    char* out = (char*)malloc(length * 4 + 1);
    char* q = out;
    size_t i;

    if (out == NULL) {
        return NULL;
    }

    for (i = 0; i < length; i++) {
        uint32_t cp = (uint32_t)src[i];

        if (cp < 0x80) {
            *q++ = (char)cp;
        } else if (cp < 0x800) {
            *q++ = (char)(0xC0 | (cp >> 6));
            *q++ = (char)(0x80 | (cp & 0x3F));
        } else if (cp < 0x10000) {
            *q++ = (char)(0xE0 | (cp >> 12));
            *q++ = (char)(0x80 | ((cp >> 6) & 0x3F));
            *q++ = (char)(0x80 | (cp & 0x3F));
        } else {
            *q++ = (char)(0xF0 | (cp >> 18));
            *q++ = (char)(0x80 | ((cp >> 12) & 0x3F));
            *q++ = (char)(0x80 | ((cp >> 6) & 0x3F));
            *q++ = (char)(0x80 | (cp & 0x3F));
        }
    }

    *q = '\0';
    return out;
}

/* Linux paths are case-sensitive; only used for the source == target check. */
static inline int _wcsicmp(const wchar_t* a, const wchar_t* b)
{
    return wcscmp(a, b);
}

/* ---- File I/O ------------------------------------------------------------- */

#define GENERIC_READ  0x80000000U
#define GENERIC_WRITE 0x40000000U

#define FILE_SHARE_READ 0x00000001

#define CREATE_ALWAYS 2
#define OPEN_EXISTING 3

#define FILE_ATTRIBUTE_NORMAL     0x00000080
#define FILE_FLAG_RANDOM_ACCESS   0x10000000
#define FILE_FLAG_SEQUENTIAL_SCAN 0x08000000

#define FILE_BEGIN 0

static inline HANDLE CreateFileW(const wchar_t* path, DWORD access, DWORD share, void* security, DWORD disposition, DWORD flags, void* template_file)
{
    char* utf8;
    int oflags = O_CLOEXEC;
    int fd;

    (void)share;
    (void)security;
    (void)template_file;

    if ((access & GENERIC_READ) && (access & GENERIC_WRITE)) {
        oflags |= O_RDWR;
    } else if (access & GENERIC_WRITE) {
        oflags |= O_WRONLY;
    } else {
        oflags |= O_RDONLY;
    }

    if (disposition == CREATE_ALWAYS) {
        oflags |= O_CREAT | O_TRUNC;
    } else if (disposition != OPEN_EXISTING) {
        errno = EINVAL;
        return INVALID_HANDLE_VALUE;
    }

    utf8 = xlcn_wide_to_utf8(path);
    if (utf8 == NULL) {
        return INVALID_HANDLE_VALUE;
    }

    fd = open(utf8, oflags, 0644);
    free(utf8);

    if (fd < 0) {
        return INVALID_HANDLE_VALUE;
    }

    if (flags & FILE_FLAG_SEQUENTIAL_SCAN) {
        posix_fadvise(fd, 0, 0, POSIX_FADV_SEQUENTIAL);
    } else if (flags & FILE_FLAG_RANDOM_ACCESS) {
        posix_fadvise(fd, 0, 0, POSIX_FADV_RANDOM);
    }

    return (HANDLE)fd;
}

static inline BOOL ReadFile(HANDLE handle, void* buffer, DWORD size, DWORD* count, void* overlapped)
{
    ssize_t n;

    (void)overlapped;

    do {
        n = read((int)handle, buffer, size);
    } while (n < 0 && errno == EINTR);

    *count = n < 0 ? 0 : (DWORD)n;
    return n >= 0;
}

static inline BOOL WriteFile(HANDLE handle, const void* buffer, DWORD size, DWORD* count, void* overlapped)
{
    ssize_t n;

    (void)overlapped;

    do {
        n = write((int)handle, buffer, size);
    } while (n < 0 && errno == EINTR);

    *count = n < 0 ? 0 : (DWORD)n;
    return n >= 0;
}

static inline BOOL SetFilePointerEx(HANDLE handle, LARGE_INTEGER distance, LARGE_INTEGER* new_position, DWORD method)
{
    off_t position;

    if (method != FILE_BEGIN) {
        errno = EINVAL;
        return FALSE;
    }

    position = lseek((int)handle, (off_t)distance.QuadPart, SEEK_SET);
    if (position == (off_t)-1) {
        return FALSE;
    }

    if (new_position != NULL) {
        new_position->QuadPart = (int64_t)position;
    }

    return TRUE;
}

static inline BOOL SetEndOfFile(HANDLE handle)
{
    off_t position = lseek((int)handle, 0, SEEK_CUR);

    return position != (off_t)-1 && ftruncate((int)handle, position) == 0;
}

static inline BOOL GetFileSizeEx(HANDLE handle, LARGE_INTEGER* size)
{
    struct stat st;

    if (fstat((int)handle, &st) != 0) {
        return FALSE;
    }

    size->QuadPart = (int64_t)st.st_size;
    return TRUE;
}

static inline BOOL CloseHandle(HANDLE handle)
{
    return close((int)handle) == 0;
}

/*
 * FileAllocationInfo reserves space without moving EOF, so use fallocate(KEEP_SIZE)
 * rather than posix_fallocate (which would extend the file). Allocation is only an
 * optimization: filesystems that cannot do it are treated as success.
 */
static inline BOOL SetFileInformationByHandle(HANDLE handle, FILE_INFO_BY_HANDLE_CLASS info_class, void* info, DWORD size)
{
    const FILE_ALLOCATION_INFO* allocation = (const FILE_ALLOCATION_INFO*)info;

    if (info_class != FileAllocationInfo || size < sizeof(FILE_ALLOCATION_INFO)) {
        errno = EINVAL;
        return FALSE;
    }

    if (allocation->AllocationSize.QuadPart <= 0) {
        return TRUE;
    }

    if (fallocate((int)handle, FALLOC_FL_KEEP_SIZE, 0, (off_t)allocation->AllocationSize.QuadPart) == 0) {
        return TRUE;
    }

    return errno == EOPNOTSUPP || errno == ENOSYS || errno == EINVAL;
}

#endif /* XLCN_COMPAT_WINDOWS_H */
