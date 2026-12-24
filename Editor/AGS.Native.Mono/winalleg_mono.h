//=============================================================================
//
// Adventure Game Studio (AGS)
//
// Copyright (C) 1999-2011 Chris Jones and 2011-2026 various contributors
// The full list of copyright holders can be found in the Copyright.txt
// file, which is part of this source code distribution.
//
// The AGS source code is provided under the Artistic License 2.0.
// A copy of this license can be found in the file License.txt and at
// https://opensource.org/license/artistic-2-0/
//
//=============================================================================
//
// Substitutes for the few parts of WinAPI and winalleg that agsnative.cpp uses
// for painting, for the platforms where neither of these is available.
//
//=============================================================================
#ifndef __AGS_NATIVE_MONO__WINALLEG_MONO_H
#define __AGS_NATIVE_MONO__WINALLEG_MONO_H

#include <memory>
#include <vector>
#include <allegro.h>
#include "gfx/bitmap.h"

#ifndef MAX_PATH
#define MAX_PATH 4096
#endif
#define MB_OK           0
#define MB_ICONWARNING  0
#define BITSPIXEL       12

// A device context which collects images painted by the native code;
// these are painted on the real surface by the managed code afterwards.
struct PaintContext
{
    struct Image
    {
        std::unique_ptr<AGS::Common::Bitmap> Bmp;
        int X = 0, Y = 0;
    };

    // Visible part of the surface; anything outside of it is not produced
    int ClipX = 0, ClipY = 0, ClipW = 0, ClipH = 0;
    std::vector<Image> Images;
};
typedef PaintContext *HDC;

void set_palette_to_hdc(HDC hdc, RGB *pal);
void blit_to_hdc(BITMAP *bitmap, HDC hdc, int src_x, int src_y, int dest_x, int dest_y, int w, int h);
void stretch_blit_to_hdc(BITMAP *bitmap, HDC hdc, int src_x, int src_y, int src_w, int src_h,
    int dest_x, int dest_y, int dest_w, int dest_h);
inline int GetDeviceCaps(HDC, int /*index*/) { return 32; }
int MessageBox(void *parent, const char *text, const char *caption, unsigned type);

#endif // __AGS_NATIVE_MONO__WINALLEG_MONO_H
