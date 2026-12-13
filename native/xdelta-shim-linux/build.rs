const UPSTREAM: &str = "../../upstream/src/XIVLauncher.XdeltaShim";

fn main() {
    let bridge = format!("{UPSTREAM}/src/xdelta_bridge.c");

    cc::Build::new()
        .file(&bridge)
        .file("compat/md5.c")
        .file("compat/encode.c")
        // compat must come first so <windows.h>/<bcrypt.h> resolve to the POSIX shims.
        .include("compat")
        .include(format!("{UPSTREAM}/vendor/xdelta3"))
        .define("XD3_USE_LARGEFILE64", "1")
        .define("XD3_WIN32", "0")
        .define("XD3_POSIX", "1")
        .define("XD3_STDIO", "0")
        .define("SIZEOF_SIZE_T", "8")
        .define("SIZEOF_UNSIGNED_LONG", "8")
        .define("SIZEOF_UNSIGNED_LONG_LONG", "8")
        .define("SIZEOF_UNSIGNED_INT", "4")
        .define("EXTERNAL_COMPRESSION", "0")
        .define("HAVE_CONFIG_H", "0")
        .define("_GNU_SOURCE", None)
        .define("_FILE_OFFSET_BITS", "64")
        .warnings(false)
        .compile("xdelta_bridge");

    println!("cargo:rustc-link-lib=pthread");
    println!("cargo:rerun-if-changed={bridge}");
    println!("cargo:rerun-if-changed=compat");
    println!("cargo:rerun-if-changed=compat/md5.c");
    println!("cargo:rerun-if-changed=compat/encode.c");
}
