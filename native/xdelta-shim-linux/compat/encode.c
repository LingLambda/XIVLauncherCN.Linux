#include <stddef.h>

extern int xdelta3_embedded_main(int argc, char** argv);

int xlcn_xdelta_encode_file(const char* s, const char* t, const char* d)
{
    const char* argv[] = { "xdelta3", "-e", "-f", "-s", s, t, d, NULL };

    return xdelta3_embedded_main(7, (char**)argv);
}
