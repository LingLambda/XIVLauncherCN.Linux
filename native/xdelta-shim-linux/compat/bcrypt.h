/*
 * Minimal BCrypt MD5 subset used by upstream xdelta_bridge.c, backed by the
 * public-domain Openwall MD5 implementation (md5.c).
 */
#ifndef XLCN_COMPAT_BCRYPT_H
#define XLCN_COMPAT_BCRYPT_H

#include <stdint.h>
#include <wchar.h>

#include "windows.h"
#include "md5.h"

typedef void*   BCRYPT_ALG_HANDLE;
typedef void*   BCRYPT_HASH_HANDLE;
typedef int32_t NTSTATUS;

#define BCRYPT_MD5_ALGORITHM L"MD5"
#define BCRYPT_OBJECT_LENGTH L"ObjectLength"

#define XLCN_STATUS_SUCCESS           ((NTSTATUS)0)
#define XLCN_STATUS_INVALID_PARAMETER ((NTSTATUS)0xC000000DU)
#define XLCN_STATUS_NOT_SUPPORTED     ((NTSTATUS)0xC00000BBU)
#define XLCN_STATUS_BUFFER_TOO_SMALL  ((NTSTATUS)0xC0000023U)

/* Non-null sentinel: the provider itself carries no state. */
static char xlcn_bcrypt_md5_provider;

static inline NTSTATUS BCryptOpenAlgorithmProvider(BCRYPT_ALG_HANDLE* algorithm, const wchar_t* algorithm_id, const wchar_t* implementation, ULONG flags)
{
    (void)flags;

    if (algorithm == NULL || algorithm_id == NULL || implementation != NULL) {
        return XLCN_STATUS_INVALID_PARAMETER;
    }

    if (wcscmp(algorithm_id, BCRYPT_MD5_ALGORITHM) != 0) {
        return XLCN_STATUS_NOT_SUPPORTED;
    }

    *algorithm = &xlcn_bcrypt_md5_provider;
    return XLCN_STATUS_SUCCESS;
}

static inline NTSTATUS BCryptGetProperty(BCRYPT_ALG_HANDLE object, const wchar_t* property, PUCHAR output, ULONG output_size, ULONG* result_size, ULONG flags)
{
    DWORD length = (DWORD)sizeof(MD5_CTX);

    (void)flags;

    if (object != &xlcn_bcrypt_md5_provider || property == NULL || result_size == NULL) {
        return XLCN_STATUS_INVALID_PARAMETER;
    }

    if (wcscmp(property, BCRYPT_OBJECT_LENGTH) != 0) {
        return XLCN_STATUS_NOT_SUPPORTED;
    }

    *result_size = sizeof(length);

    if (output == NULL || output_size < sizeof(length)) {
        return XLCN_STATUS_BUFFER_TOO_SMALL;
    }

    memcpy(output, &length, sizeof(length));
    return XLCN_STATUS_SUCCESS;
}

static inline NTSTATUS BCryptCreateHash(BCRYPT_ALG_HANDLE algorithm, BCRYPT_HASH_HANDLE* hash, PUCHAR object, ULONG object_size, PUCHAR secret, ULONG secret_size, ULONG flags)
{
    (void)flags;

    if (algorithm != &xlcn_bcrypt_md5_provider || hash == NULL || object == NULL || object_size < sizeof(MD5_CTX) || secret != NULL || secret_size != 0) {
        return XLCN_STATUS_INVALID_PARAMETER;
    }

    MD5_Init((MD5_CTX*)object);
    *hash = object;
    return XLCN_STATUS_SUCCESS;
}

static inline NTSTATUS BCryptHashData(BCRYPT_HASH_HANDLE hash, PUCHAR input, ULONG input_size, ULONG flags)
{
    (void)flags;

    MD5_Update((MD5_CTX*)hash, input, input_size);
    return XLCN_STATUS_SUCCESS;
}

static inline NTSTATUS BCryptFinishHash(BCRYPT_HASH_HANDLE hash, PUCHAR output, ULONG output_size, ULONG flags)
{
    (void)flags;

    if (output_size != 16) {
        return XLCN_STATUS_INVALID_PARAMETER;
    }

    MD5_Final(output, (MD5_CTX*)hash);
    return XLCN_STATUS_SUCCESS;
}

/* The hash object lives in caller-owned memory; nothing to release. */
static inline NTSTATUS BCryptDestroyHash(BCRYPT_HASH_HANDLE hash)
{
    (void)hash;
    return XLCN_STATUS_SUCCESS;
}

static inline NTSTATUS BCryptCloseAlgorithmProvider(BCRYPT_ALG_HANDLE algorithm, ULONG flags)
{
    (void)algorithm;
    (void)flags;
    return XLCN_STATUS_SUCCESS;
}

#endif /* XLCN_COMPAT_BCRYPT_H */
