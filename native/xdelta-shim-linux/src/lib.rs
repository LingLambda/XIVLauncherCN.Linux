// Upstream exports, verbatim (brings `c_char`/`c_int` etc. into scope).
include!("../../../upstream/src/XIVLauncher.XdeltaShim/src/lib.rs");

unsafe extern "C" {
    fn xlcn_xdelta_encode_file(source: *const c_char, target: *const c_char, delta: *const c_char) -> c_int;
}

/// Test-only: encodes `target` against `source` into `delta` (xdelta3 -e -f -s).
#[unsafe(no_mangle)]
pub unsafe extern "C" fn xlcn_xdelta_encode_file_utf8(
    source: *const c_char,
    target: *const c_char,
    delta: *const c_char,
) -> c_int {
    if source.is_null() || target.is_null() || delta.is_null() {
        return 2;
    }

    unsafe { xlcn_xdelta_encode_file(source, target, delta) }
}
