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
// C interface to the Editor's native code, meant for Mono, which cannot load
// the mixed-mode (C++/CLI) AGS.Native assembly. The managed counterpart is found
// in the AGS.Native.Mono.csproj.
//
// Functions return "false" (or null) in case of error, the error's text is then
// retrieved by AgsNative_GetError(). Any variable-sized data is retrieved by
// AgsNative_GetData() following the call which has generated it.
//
//=============================================================================
// Shares all the unmanaged code with the C++/CLI variant
#include "../AGS.Native/agsnative.cpp"

#include <stdexcept>
#include "ac/inventoryiteminfo.h"
#include "ac/mousecursor.h"
#include "ac/spritefile.h"
#include "ac/wordsdictionary.h"
#include "data/data_helpers.h"
#include "data/multifilelib.h"
#include "game/customproperties.h"
#include "game/main_game_file.h"
#include "script/cc_internal.h"
#include "script/cs_compiler.h"
#include "util/ini_util.h"
#include "datastream.h"

#define AGSAPI extern "C" __attribute__((visibility("default")))

using AGS::Common::StringIMap;

static thread_local std::string last_error;
static thread_local DataOut data_out;
typedef void (*MessageBoxCallback)(const char *text, const char *caption);
static MessageBoxCallback message_box_cb = nullptr;

// Runs the function, storing the text of any exception for the managed code
template <typename TFunc>
static bool Guard(TFunc func)
{
    last_error.clear();
    try
    {
        func();
        return true;
    }
    catch (const std::exception &e)
    {
        last_error = e.what();
        if (last_error.empty())
            last_error = "Unknown error";
        return false;
    }
}

static void ThrowOnError(const HAGSError &err)
{
    if (!err)
        throw std::runtime_error(err->FullMessage().GetCStr());
}

void ThrowManagedException(const char *message)
{
    throw std::runtime_error(message);
}

int MessageBox(void*, const char *text, const char *caption, unsigned)
{
    if (message_box_cb)
        message_box_cb(text, caption);
    return 1;
}

AGSAPI const char *AgsNative_GetError() { return last_error.c_str(); }
AGSAPI const void *AgsNative_GetData(int *length)
{
    *length = static_cast<int>(data_out.GetLength());
    return data_out.GetData();
}
AGSAPI void AgsNative_SetMessageBoxCallback(MessageBoxCallback cb) { message_box_cb = cb; }

//-----------------------------------------------------------------------------
// Painting
//-----------------------------------------------------------------------------

void set_palette_to_hdc(HDC, RGB *pal)
{
    set_palette(pal);
}

void blit_to_hdc(BITMAP *bitmap, HDC hdc, int src_x, int src_y, int dest_x, int dest_y, int w, int h)
{
    stretch_blit_to_hdc(bitmap, hdc, src_x, src_y, w, h, dest_x, dest_y, w, h);
}

void stretch_blit_to_hdc(BITMAP *bitmap, HDC hdc, int src_x, int src_y, int src_w, int src_h,
    int dest_x, int dest_y, int dest_w, int dest_h)
{
    if (src_w <= 0 || src_h <= 0 || dest_w <= 0 || dest_h <= 0)
        return;
    const int x1 = std::max(dest_x, hdc->ClipX);
    const int y1 = std::max(dest_y, hdc->ClipY);
    const int x2 = std::min(dest_x + dest_w, hdc->ClipX + hdc->ClipW);
    const int y2 = std::min(dest_y + dest_h, hdc->ClipY + hdc->ClipH);
    if (x1 >= x2 || y1 >= y2)
        return;

    PaintContext::Image image;
    image.X = x1;
    image.Y = y1;
    image.Bmp.reset(BitmapHelper::CreateBitmap(x2 - x1, y2 - y1, 32));
    const int depth = bitmap_color_depth(bitmap);
    std::vector<int> src_col(x2 - x1);
    for (int x = x1; x < x2; ++x)
        src_col[x - x1] = src_x + static_cast<int>(static_cast<int64_t>(x - dest_x) * src_w / dest_w);
    for (int y = y1; y < y2; ++y)
    {
        const int sy = src_y + static_cast<int>(static_cast<int64_t>(y - dest_y) * src_h / dest_h);
        uint32_t *dst = reinterpret_cast<uint32_t*>(image.Bmp->GetScanLineForWriting(y - y1));
        for (size_t i = 0; i < src_col.size(); ++i)
        {
            const int c = getpixel(bitmap, src_col[i], sy);
            dst[i] = (depth == 32) ?
                (static_cast<uint32_t>(c) | 0xFF000000u) :
                static_cast<uint32_t>(makeacol32(getr_depth(depth, c), getg_depth(depth, c), getb_depth(depth, c), 255));
        }
    }
    hdc->Images.push_back(std::move(image));
}

AGSAPI PaintContext *AgsNative_BeginPaint(int clip_x, int clip_y, int clip_w, int clip_h)
{
    PaintContext *hdc = new PaintContext();
    hdc->ClipX = clip_x;
    hdc->ClipY = clip_y;
    hdc->ClipW = clip_w;
    hdc->ClipH = clip_h;
    return hdc;
}

AGSAPI bool AgsNative_GetPaintedImage(PaintContext *hdc, int index,
    const void **pixels, int *stride, int *x, int *y, int *width, int *height)
{
    if (index < 0 || static_cast<size_t>(index) >= hdc->Images.size())
        return false;
    const PaintContext::Image &image = hdc->Images[index];
    *pixels = image.Bmp->GetData();
    *stride = image.Bmp->GetWidth() * 4;
    *x = image.X;
    *y = image.Y;
    *width = image.Bmp->GetWidth();
    *height = image.Bmp->GetHeight();
    return true;
}

AGSAPI void AgsNative_EndPaint(PaintContext *hdc) { delete hdc; }

//-----------------------------------------------------------------------------
// Bitmap exchange
//-----------------------------------------------------------------------------

// Description of a locked managed bitmap; must match NativeBitmapData in NativeLibrary.cs
struct ManagedBitmap
{
    const void *Pixels;
    const uint32_t *Palette; // in ARGB
    int32_t Width;
    int32_t Height;
    int32_t Stride;
    int32_t ColorDepth;
    int32_t PaletteLength;
    int32_t HasAlpha;
};

static void ConvertPaletteToNativeFormat(AGSBitmap *dst, RGB *imgpal, const ManagedBitmap &bmp, bool normalize_trans)
{
    for (int i = 0; i < 256; ++i)
    {
        // Image may have an arbitrary palette size, fill any missing colours with transparent black
        const uint32_t argb = i < bmp.PaletteLength ? bmp.Palette[i] : 0;
        imgpal[i].a = (argb >> 24) & 0xFF;
        imgpal[i].r = (argb >> 16) & 0xFF;
        imgpal[i].g = (argb >> 8) & 0xFF;
        imgpal[i].b = argb & 0xFF;
        if ((thisgame.color_depth == 1) && (i < bmp.PaletteLength))
        {
            // allegro palette is 0-63
            imgpal[i].r /= 4;
            imgpal[i].g /= 4;
            imgpal[i].b /= 4;
            imgpal[i].a = 255; // opaque
        }
    }

    if (normalize_trans)
        NormalizePaletteTransparency(dst, imgpal, std::min(256, bmp.PaletteLength));
}

static std::unique_ptr<AGSBitmap> CreateBlockFromBitmap(const ManagedBitmap &bmp, RGB *imgpal,
    bool fix_color_depth, bool import_alpha, bool keep_transparency, bool fix_palette)
{
    const int src_depth = bmp.ColorDepth;
    const int dst_depth = std::max(8, src_depth);

    if ((thisgame.color_depth == 1) && (src_depth > 8))
        throw std::runtime_error("You cannot import a hi-colour or true-colour image into a 256-colour game.");

    std::unique_ptr<AGSBitmap> tempsprite(BitmapHelper::CreateBitmapFromPixels(bmp.Width, bmp.Height, dst_depth,
        static_cast<const uint8_t*>(bmp.Pixels), src_depth, bmp.Stride));
    if (!tempsprite)
        throw std::runtime_error("Failed to create bitmap of compatible color depth. Could be unsupported image format.");

    if (src_depth <= 8)
        ConvertPaletteToNativeFormat(tempsprite.get(), imgpal, bmp, keep_transparency && fix_palette);

    const int final_depth = thisgame.color_depth * 8;
    if ((dst_depth == final_depth) || !fix_color_depth)
        return tempsprite;

    // Upgrade bitmap to the game's color depth
    std::unique_ptr<AGSBitmap> final_sprite(
        BitmapHelper::CreateBitmap(tempsprite->GetWidth(), tempsprite->GetHeight(), final_depth));
    if (!final_sprite)
        throw std::runtime_error("Not enough memory to convert the image.");

    if (dst_depth == 8)
        select_palette(imgpal);
    const int old_conv = get_color_conversion();
    set_color_conversion(keep_transparency ?
        (old_conv | COLORCONV_KEEP_TRANS) : (old_conv & ~COLORCONV_KEEP_TRANS));

    if ((dst_depth == 8) && (final_depth > 8))
    {
        if (import_alpha && (final_depth == 32))
            Convert8BitARGBTo32(tempsprite.get(), imgpal, final_sprite.get());
        else
            Convert8BitToHiColor(tempsprite.get(), imgpal, final_sprite.get(), keep_transparency);
    }
    else // let allegro do its own conversions
    {
        // Allegro's blit keeps only the exact 32-bit mask color (with zero alpha) transparent;
        // when downgrading a 32-bit image, also treat zero alpha and opaque magenta as transparent.
        if (keep_transparency && (dst_depth == 32) && (final_depth < 32))
            ReplaceTransparentWithMask32(tempsprite.get());
        final_sprite->Blit(tempsprite.get(), 0, 0, 0, 0, tempsprite->GetWidth(), tempsprite->GetHeight());
    }

    set_color_conversion(old_conv);
    if (dst_depth == 8)
        unselect_palette();
    return final_sprite;
}

static std::unique_ptr<AGSBitmap> CreateNativeBitmap(const ManagedBitmap &bmp, int import_method, int trans_color,
    bool remap_colors, bool use_bg_slots, bool alpha_channel, int *out_flags)
{
    // Safety check: if requested alpha channel, test if bitmap contains one
    alpha_channel = alpha_channel && (thisgame.color_depth == 4) && bmp.HasAlpha;

    RGB imgpal[256];
    const bool keep_trans = (import_method != SIMP_NONE);
    const bool fix_palette = (import_method != SIMP_INDEX0) && (import_method != SIMP_INDEX);
    std::unique_ptr<AGSBitmap> tempsprite = CreateBlockFromBitmap(bmp, imgpal, true, alpha_channel, keep_trans, fix_palette);

    // Prior to transparency conversion, deal with 32-bit alpha channel:
    // either convert zero-alpha pixels to standard mask color, or to opaque color
    int flags = 0;
    if (tempsprite->GetColorDepth() == 32)
    {
        if (alpha_channel)
        {
            flags |= SPF_ALPHACHANNEL;
            BitmapHelper::ReplaceZeroAlphaWithRGBMask(tempsprite.get());
        }
        else
        {
            BitmapHelper::MakeOpaqueSkipMask(tempsprite.get());
        }
    }

    int transcol = 0;
    sort_out_transparency(tempsprite.get(), import_method, trans_color, imgpal, bmp.ColorDepth, transcol);
    if ((thisgame.color_depth == 1) && remap_colors)
        sort_out_palette(tempsprite.get(), imgpal, use_bg_slots, transcol);

    if (out_flags)
        *out_flags = flags;
    return tempsprite;
}

// Writes the bitmap to the output data; formats which are not
// supported by the Mono's System.Drawing are converted to 32-bit
static void WriteBitmap(const AGSBitmap *bmp, bool use_alpha)
{
    std::unique_ptr<AGSBitmap> converted;
    const int depth = bmp->GetColorDepth();
    if (depth == 15 || depth == 16)
    {
        converted.reset(BitmapHelper::CreateBitmapCopy(const_cast<AGSBitmap*>(bmp), 32));
        bmp = converted.get();
    }

    data_out.Clear();
    data_out.Int(bmp->GetWidth());
    data_out.Int(bmp->GetHeight());
    data_out.Int(bmp->GetColorDepth());
    data_out.Bool(use_alpha && (depth == 32));
    if (depth == 8)
    {
        for (int i = 0; i < 256; ++i)
            data_out.Int((i == 0 ? 0 : 0xFF000000u) |
                ((palette[i].r * 4) << 16) | ((palette[i].g * 4) << 8) | (palette[i].b * 4));
    }
    for (int y = 0; y < bmp->GetHeight(); ++y)
        data_out.Bytes(bmp->GetScanLine(y), bmp->GetWidth() * bmp->GetBPP());
}

static void WriteBitmap32(AGSBitmap *bmp, int width, int height, bool use_alpha)
{
    std::unique_ptr<AGSBitmap> temp(BitmapHelper::CreateBitmap(bmp->GetWidth(), bmp->GetHeight(), 32));
    if (bmp->GetColorDepth() == 8)
        select_palette(palette);
    temp->Blit(bmp, 0, 0, 0, 0, bmp->GetWidth(), bmp->GetHeight());
    if (bmp->GetColorDepth() == 8)
        unselect_palette();

    if ((width != bmp->GetWidth()) || (height != bmp->GetHeight()))
    {
        std::unique_ptr<AGSBitmap> scaled(BitmapHelper::CreateBitmap(width, height, 32));
        if (!scaled)
            throw std::runtime_error("Not enough memory to convert the image.");
        scaled->StretchBlt(temp.get(), RectWH(0, 0, bmp->GetWidth(), bmp->GetHeight()), RectWH(0, 0, width, height));
        temp = std::move(scaled);
    }
    WriteBitmap(temp.get(), use_alpha && (bmp->GetColorDepth() == 32));
}

//-----------------------------------------------------------------------------
// Initialization and game settings
//-----------------------------------------------------------------------------

AGSAPI bool AgsNative_Initialize()
{
    return Guard([] {
        if (!initialize_native())
            throw std::runtime_error("Native initialization failed.");
    });
}

AGSAPI void AgsNative_Shutdown() { shutdown_native(); }

AGSAPI bool AgsNative_SetGameDir(const char *path)
{
    return Guard([=] {
        AssetMgr->RemoveAllLibraries();
        AssetMgr->AddLibrary(path);
    });
}

AGSAPI void AgsNative_SetPaletteEntry(int index, int r, int g, int b)
{
    palette[index].r = r / 4;
    palette[index].g = g / 4;
    palette[index].b = b / 4;
}

AGSAPI void AgsNative_PaletteUpdated()
{
    set_palette(palette);
    copy_global_palette_to_room_palette(thisroom);
}

AGSAPI bool AgsNative_UpdateGame(const void *data, int length)
{
    return Guard([=] {
        DataIn in(data, length);
        set_uformat(in.Bool() ? U_UTF8 : U_ASCII);
        thisgame.color_depth = in.Int();
        thisgame.options[OPT_NATIVECOORDINATES] = in.Int();
        thisgame.options[OPT_RELATIVEASSETRES] = in.Int();
        // For backwards compatibility, save letterbox-by-design games as having non-custom resolution
        thisgame.options[OPT_LETTERBOX] = in.Int();
        const GameResolutionType legacy_res = static_cast<GameResolutionType>(in.Int());
        const int width = in.Int();
        const int height = in.Int();
        if (thisgame.options[OPT_LETTERBOX])
            thisgame.SetDefaultResolution(legacy_res);
        else
            thisgame.SetDefaultResolution(::Size(width, height));
        thisgame.options[OPT_ANTIALIASFONTS] = in.Int();
        thisgame.options[OPT_CLIPGUICONTROLS] = in.Int();
        thisgame.options[OPT_GAMETEXTENCODING] = in.Int();
        AGS::Common::GUI::Options.ClipControls = thisgame.options[OPT_CLIPGUICONTROLS] != 0;
        // ensure that the sprite import knows about pal slots
        for (int i = 0; i < 256; ++i)
            thisgame.paluses[i] = in.Bool() ? PAL_BACKGROUND : PAL_GAMEWIDE;
    });
}

//-----------------------------------------------------------------------------
// Fonts
//-----------------------------------------------------------------------------

AGSAPI void AgsNative_SetFontCount(int count)
{
    thisgame.numfonts = count;
    thisgame.fonts.resize(count);
}

AGSAPI void AgsNative_FreeFont(int font) { freefont(font); }

AGSAPI bool AgsNative_UpdateFont(int font, const void *data, int length, bool force_update)
{
    return Guard([=] {
        DataIn in(data, length);
        FontInfo &finfo = thisgame.fonts.at(font);
        const FontInfo old_info = finfo;
        finfo.Size = in.Int();
        finfo.SizeMultiplier = in.Int();
        finfo.YOffset = in.Int();
        finfo.LineSpacing = in.Int();
        finfo.CharacterSpacing = in.Int();
        finfo.Flags = in.Int();
        finfo.Outline = in.Int();
        finfo.AutoOutlineStyle = static_cast<enum FontInfo::AutoOutlineStyle>(in.Int());
        finfo.AutoOutlineThickness = in.Int();

        if (force_update ||
            finfo.Size != old_info.Size ||
            finfo.SizeMultiplier != old_info.SizeMultiplier ||
            finfo.Flags != old_info.Flags)
            reload_font(font);
        else
            set_fontinfo(font, finfo);

        data_out.Clear();
        data_out.Str(get_font_name(font));
        data_out.Int(get_font_real_height(font));
    });
}

AGSAPI bool AgsNative_ReloadFont(int font)
{
    return Guard([=] {
        if (!reload_font(font))
            throw std::runtime_error("No supported font renderer was able to load the font.");
    });
}

AGSAPI bool AgsNative_MeasureFontHeight(const char *filename, int pixel_height, int *height)
{
    return measure_font_height(filename, pixel_height, *height);
}

AGSAPI bool AgsNative_ImportSCIFont(const char *filename, int font)
{
    return Guard([=] { ThrowOnError(import_sci_font(filename, font)); });
}

AGSAPI void AgsNative_GetFontMetrics(int font, int *last_char, int *left, int *top, int *width, int *height)
{
    Rect bbox;
    GetFontMetrics(font, *last_char, bbox);
    *left = bbox.Left;
    *top = bbox.Top;
    *width = bbox.GetWidth();
    *height = bbox.GetHeight();
}

AGSAPI void AgsNative_GetFontValidCharacters(int font)
{
    std::vector<int> codes;
    GetFontValidCharacters(font, codes);
    data_out.Clear();
    data_out.Int(static_cast<int>(codes.size()));
    for (int c : codes)
        data_out.Int(c);
}

AGSAPI bool AgsNative_DrawFont(PaintContext *hdc, int font, bool ansi_mode, bool only_valid_chars,
    int dc_atx, int dc_aty, int draw_atx, int draw_aty, int cell_w, int cell_h, int cell_space_x, int cell_space_y,
    int col_count, int row_count, int first_cell, float scaling)
{
    return Guard([=] {
        DrawFontAt(hdc, font, ansi_mode, only_valid_chars, dc_atx, dc_aty, draw_atx, draw_aty,
            cell_w, cell_h, cell_space_x, cell_space_y, col_count, row_count, first_cell, scaling);
    });
}

AGSAPI bool AgsNative_DrawText(PaintContext *hdc, const char *text, int font, bool right_to_left, bool draw_outline,
    int dc_atx, int dc_aty, int dc_width, int dc_height, int text_atx, int text_aty, int max_width, float scaling)
{
    return Guard([=] {
        if (font >= thisgame.numfonts)
            return;
        DrawTextUsingFontAt(hdc, text, font, right_to_left, draw_outline, dc_atx, dc_aty, dc_width, dc_height,
            text_atx, text_aty, max_width, scaling);
    });
}

//-----------------------------------------------------------------------------
// Sprites
//-----------------------------------------------------------------------------

AGSAPI bool AgsNative_ResetSpriteFile(const char *spritefile, const char *indexfile)
{
    return Guard([=] {
        ThrowOnError(spritefile ? reset_sprite_file(spritefile, indexfile) : reset_sprite_file());
    });
}

AGSAPI void AgsNative_DetachSpriteFile() { spriteset.DetachFile(); }
AGSAPI bool AgsNative_GetSpritesModified() { return spritesModified; }
AGSAPI void AgsNative_SetSpritesModified(bool modified) { spritesModified = modified; }
AGSAPI int AgsNative_GetSpriteCompression() { return spriteset.GetSpriteCompression(); }
AGSAPI int AgsNative_GetSpriteStoreFlags() { return spriteset.GetStoreFlags(); }

AGSAPI bool AgsNative_SaveSprites(const char *spritefile, const char *indexfile, int store_flags, int compress, bool *index_saved)
{
    return Guard([=] {
        AGS::Common::SpriteFileIndex index;
        ThrowOnError(spriteset.SaveToFile(spritefile, store_flags,
            static_cast<AGS::Common::SpriteCompression>(compress), index));
        *index_saved = static_cast<bool>(AGS::Common::SaveSpriteIndex(indexfile, index));
    });
}

// Makes sure that the sprite slot exists and assigns its flags; returns false if the sprite was missing
AGSAPI bool AgsNative_RegisterSprite(int slot, int flags)
{
    const bool exists = spriteset.DoesSpriteExist(slot);
    if (!exists)
        spriteset.SetEmptySprite(slot, true); // mark as an asset to prevent disposal on reload
    thisgame.SpriteInfos[slot].Flags = flags;
    return exists;
}

AGSAPI int AgsNative_GetSpriteSlotCount() { return static_cast<int>(spriteset.GetSpriteSlotCount()); }
AGSAPI bool AgsNative_DoesSpriteExist(int slot) { return DoesSpriteExist(slot); }
AGSAPI void AgsNative_DeleteSprite(int slot) { deleteSprite(slot); }
AGSAPI int AgsNative_GetSpriteColorDepth(int slot) { return GetSpriteColorDepth(slot); }

AGSAPI bool AgsNative_LoadSprite(int slot, int *width, int *height, int *color_depth)
{
    AGSBitmap *spr = spriteset[slot];
    if (!spr)
        return false;
    *width = spr->GetWidth();
    *height = spr->GetHeight();
    *color_depth = spr->GetColorDepth();
    return true;
}

AGSAPI void AgsNative_GetSpriteInfo(int slot, int *width, int *height, int *flags)
{
    ::SpriteInfo info;
    GetSpriteInfo(slot, info);
    *width = info.Width;
    *height = info.Height;
    *flags = info.Flags;
}

AGSAPI int AgsNative_FindFreeSprite(int slot, const int *replaceable, int count)
{
    return FindNearestFreeSpriteNumber(slot, std::vector<int>(replaceable, replaceable + count));
}

AGSAPI void AgsNative_ChangeSpriteNumber(int old_slot, int new_slot) { change_sprite_number(old_slot, new_slot); }

AGSAPI void AgsNative_ChangeSpriteNumbers(const int *old_slots, const int *new_slots, int count)
{
    change_sprite_numbers(std::vector<int>(old_slots, old_slots + count), std::vector<int>(new_slots, new_slots + count));
}

AGSAPI void AgsNative_UpdateSpriteResolution(int slot, bool var_res, bool high_res)
{
    update_sprite_resolution(slot, var_res, high_res);
}

AGSAPI bool AgsNative_CropSprites(const int *slots, int count, bool symmetric, int *left, int *top, int *width, int *height)
{
    Rect crop;
    const bool result = crop_sprite_edges(std::vector<int>(slots, slots + count), symmetric, &crop) != 0;
    *left = crop.Left;
    *top = crop.Top;
    *width = crop.GetWidth();
    *height = crop.GetHeight();
    return result;
}

// Adds new sprite if slot is negative, otherwise replaces an existing one
AGSAPI bool AgsNative_ImportSprite(int *slot, const ManagedBitmap *bmp, int import_method, int trans_color,
    bool remap_colors, bool use_bg_slots, bool alpha_channel)
{
    return Guard([=] {
        int flags = 0;
        std::unique_ptr<AGSBitmap> sprite = CreateNativeBitmap(*bmp, import_method, trans_color,
            remap_colors, use_bg_slots, alpha_channel, &flags);
        if (*slot < 0)
            *slot = AddNewSprite(sprite, flags);
        else
            SetNewSprite(*slot, sprite, flags);
    });
}

AGSAPI bool AgsNative_GetSpriteBitmap(int slot)
{
    return Guard([=] {
        AGSBitmap *sprite = get_sprite(slot);
        if (!sprite)
            throw std::runtime_error("Unable to find sprite " + std::to_string(slot));
        WriteBitmap(sprite, (thisgame.SpriteInfos[slot].Flags & SPF_ALPHACHANNEL) != 0);
    });
}

AGSAPI bool AgsNative_GetSpriteBitmap32(int slot, int width, int height)
{
    return Guard([=] {
        AGSBitmap *sprite = get_sprite(slot);
        if (!sprite)
            throw std::runtime_error("Unable to find sprite " + std::to_string(slot));
        WriteBitmap32(sprite, width, height, (thisgame.SpriteInfos[slot].Flags & SPF_ALPHACHANNEL) != 0);
    });
}

AGSAPI bool AgsNative_DrawSprite(PaintContext *hdc, int x, int y, int slot, bool flip)
{
    return Guard([=] { drawSprite(hdc, x, y, slot, flip); });
}

AGSAPI bool AgsNative_DrawSpriteStretch(PaintContext *hdc, int x, int y, int width, int height, int slot, bool flip)
{
    return Guard([=] { drawSpriteStretch(hdc, x, y, width, height, slot, flip); });
}

AGSAPI bool AgsNative_DrawBlockOfColour(PaintContext *hdc, int x, int y, int width, int height, int color)
{
    return Guard([=] { drawBlockOfColour(hdc, x, y, width, height, color); });
}

AGSAPI bool AgsNative_DrawViewLoop(PaintContext *hdc, const int *pics, const bool *flipped, int frame_count,
    int x, int y, int size, const int *selected, int selected_count)
{
    return Guard([=] {
        std::vector<::ViewFrame> frames(frame_count);
        for (int i = 0; i < frame_count; ++i)
        {
            frames[i].pic = pics[i];
            frames[i].flags = flipped[i] ? VFLG_FLIPSPRITE : 0;
        }
        doDrawViewLoop(hdc, frames, x, y, size, std::vector<int>(selected, selected + selected_count));
    });
}

//-----------------------------------------------------------------------------
// Sprite files
//-----------------------------------------------------------------------------

struct NativeSpriteReader
{
    AGS::Common::SpriteFile File;
    std::vector<::Size> Metrics;
};

struct NativeRawSprite
{
    AGS::Common::SpriteDatHeader Header;
    std::vector<uint8_t> Data;
};

AGSAPI NativeSpriteReader *AgsNative_OpenSpriteReader(const char *filename, const char *index_filename)
{
    NativeSpriteReader *reader = new NativeSpriteReader();
    std::unique_ptr<Stream> in(AGSFile::OpenFileRead(filename));
    std::unique_ptr<Stream> in_index;
    if (index_filename)
        in_index = std::unique_ptr<Stream>(AGSFile::OpenFileRead(index_filename));
    if (in)
        reader->File.OpenFile(std::move(in), std::move(in_index), reader->Metrics);
    return reader;
}

AGSAPI void AgsNative_CloseSpriteReader(NativeSpriteReader *reader) { delete reader; }

AGSAPI AGSBitmap *AgsNative_ReadSprite(NativeSpriteReader *reader, int slot)
{
    AGS::Common::PixelBuffer pxbuf;
    if (!reader->File.LoadSprite(slot, pxbuf))
        return nullptr;
    return new AGSBitmap(std::move(pxbuf));
}

AGSAPI bool AgsNative_GetBitmap(const AGSBitmap *bmp, bool use_alpha)
{
    return Guard([=] { WriteBitmap(bmp, use_alpha); });
}

AGSAPI void AgsNative_FreeBitmap(AGSBitmap *bmp) { delete bmp; }
AGSAPI NativeRawSprite *AgsNative_CreateRawSprite() { return new NativeRawSprite(); }
AGSAPI void AgsNative_FreeRawSprite(NativeRawSprite *raw) { delete raw; }

AGSAPI bool AgsNative_ReadRawSprite(NativeSpriteReader *reader, int slot, NativeRawSprite *raw)
{
    return static_cast<bool>(reader->File.LoadRawData(slot, raw->Header, raw->Data));
}

AGSAPI AGS::Common::SpriteFileWriter *AgsNative_OpenSpriteWriter(const char *filename)
{
    AGS::Common::SpriteFileWriter *writer = nullptr;
    Guard([&] {
        std::unique_ptr<Stream> out(AGSFile::CreateFile(filename));
        if (!out)
            throw std::runtime_error("Failed to open sprite file for writing.");
        writer = new AGS::Common::SpriteFileWriter(std::move(out));
    });
    return writer;
}

AGSAPI void AgsNative_CloseSpriteWriter(AGS::Common::SpriteFileWriter *writer) { delete writer; }

AGSAPI void AgsNative_BeginSpriteFile(AGS::Common::SpriteFileWriter *writer, int store_flags, int compress)
{
    writer->Begin(store_flags, static_cast<AGS::Common::SpriteCompression>(compress));
}

AGSAPI bool AgsNative_WriteBitmap(AGS::Common::SpriteFileWriter *writer, const ManagedBitmap *bmp)
{
    return Guard([=] {
        RGB imgpal[256];
        writer->WriteBitmap(CreateBlockFromBitmap(*bmp, imgpal, true, true, true, true)->GetBitmapData());
    });
}

AGSAPI bool AgsNative_WriteSprite(AGS::Common::SpriteFileWriter *writer, const ManagedBitmap *bmp, int import_method,
    int trans_color, bool remap_colors, bool use_bg_slots, bool alpha_channel)
{
    return Guard([=] {
        writer->WriteBitmap(CreateNativeBitmap(*bmp, import_method, trans_color,
            remap_colors, use_bg_slots, alpha_channel, nullptr)->GetBitmapData());
    });
}

AGSAPI void AgsNative_WriteNativeBitmap(AGS::Common::SpriteFileWriter *writer, AGSBitmap *bmp)
{
    writer->WriteBitmap(bmp->GetBitmapData());
}

AGSAPI void AgsNative_WriteRawSprite(AGS::Common::SpriteFileWriter *writer, NativeRawSprite *raw)
{
    writer->WriteRawData(raw->Header, raw->Data.data(), raw->Data.size());
}

AGSAPI void AgsNative_WriteEmptySlot(AGS::Common::SpriteFileWriter *writer) { writer->WriteEmptySlot(); }

AGSAPI AGS::Common::SpriteFileIndex *AgsNative_EndSpriteFile(AGS::Common::SpriteFileWriter *writer)
{
    writer->Finalize();
    return new AGS::Common::SpriteFileIndex(writer->GetIndex());
}

AGSAPI void AgsNative_FreeSpriteIndex(AGS::Common::SpriteFileIndex *index) { delete index; }

AGSAPI void AgsNative_WriteSpriteIndex(const char *filename, const AGS::Common::SpriteFileIndex *index)
{
    AGS::Common::SaveSpriteIndex(filename, *index);
}

//-----------------------------------------------------------------------------
// GUI
//-----------------------------------------------------------------------------

static void ReadControl(DataIn &in, GUIMain *gui)
{
    const AGS::Common::GUIControlType type = static_cast<AGS::Common::GUIControlType>(in.Int());
    switch (type)
    {
    case Common::kGUIButton:
    {
        guibuts.push_back(GUIButton());
        GUIButton &btn = guibuts.back();
        btn.SetNormalImage(in.Int());
        if (in.Bool()) // not a text window's edge
        {
            btn.SetBorderShadeColor(in.Int());
            btn.SetTextColor(in.Int());
            btn.SetTextOutlineColor(in.Int());
            btn.SetMouseOverBackColor(in.Int());
            btn.SetPushedBackColor(in.Int());
            btn.SetMouseOverBorderColor(in.Int());
            btn.SetPushedBorderColor(in.Int());
            btn.SetMouseOverTextColor(in.Int());
            btn.SetPushedTextColor(in.Int());
            btn.SetDynamicColors(in.Bool());
            btn.SetFlatStyle(in.Bool());
            btn.SetFont(in.Int());
            btn.SetMouseOverImage(in.Int());
            btn.SetPushedImage(in.Int());
            btn.SetTextAlignment(static_cast<::FrameAlignment>(in.Int()));
            btn.SetWrapText(in.Bool());
            btn.SetClipImage(in.Bool());
            btn.SetText(AGS::Common::StrUtil::Unescape(in.Str()));
        }
        gui->AddControl(type, guibuts.size() - 1, &btn);
        break;
    }
    case Common::kGUILabel:
    {
        guilabels.push_back(GUILabel());
        GUILabel &label = guilabels.back();
        label.SetTextColor(in.Int());
        label.SetTextOutlineColor(in.Int());
        label.SetFont(in.Int());
        label.SetTextAlignment(static_cast<::FrameAlignment>(in.Int()));
        label.SetText(AGS::Common::StrUtil::Unescape(in.Str()));
        gui->AddControl(type, guilabels.size() - 1, &label);
        break;
    }
    case Common::kGUITextBox:
    {
        guitext.push_back(GUITextBox());
        GUITextBox &textbox = guitext.back();
        textbox.SetTextColor(in.Int());
        textbox.SetTextOutlineColor(in.Int());
        textbox.SetFont(in.Int());
        textbox.SetTextAlignment(static_cast<::FrameAlignment>(in.Int()));
        gui->AddControl(type, guitext.size() - 1, &textbox);
        break;
    }
    case Common::kGUIListBox:
    {
        guilist.push_back(GUIListBox());
        GUIListBox &listbox = guilist.back();
        listbox.SetTextColor(in.Int());
        listbox.SetTextOutlineColor(in.Int());
        listbox.SetFont(in.Int());
        listbox.SetSelectedTextColor(in.Int());
        listbox.SetSelectedBgColor(in.Int());
        listbox.SetTextAlignment(static_cast<::FrameAlignment>(in.Int()));
        listbox.SetTranslated(in.Bool());
        listbox.SetShowArrows(in.Bool());
        gui->AddControl(type, guilist.size() - 1, &listbox);
        break;
    }
    case Common::kGUISlider:
    {
        guislider.push_back(GUISlider());
        GUISlider &slider = guislider.back();
        slider.SetMinValue(in.Int());
        slider.SetMaxValue(in.Int());
        slider.SetValue(in.Int());
        slider.SetHandleImage(in.Int());
        slider.SetHandleOffset(in.Int());
        slider.SetHandleColor(in.Int());
        slider.SetBorderShadeColor(in.Int());
        slider.SetBgImage(in.Int());
        gui->AddControl(type, guislider.size() - 1, &slider);
        break;
    }
    case Common::kGUIInvWindow:
    {
        guiinv.push_back(GUIInvWindow());
        GUIInvWindow &inv = guiinv.back();
        inv.SetCharacterID(in.Int());
        inv.SetItemWidth(in.Int());
        inv.SetItemHeight(in.Int());
        gui->AddControl(type, guiinv.size() - 1, &inv);
        break;
    }
    default:
        throw std::runtime_error("Unknown control type found");
    }

    Common::GUIObject *obj = gui->GetControl(gui->GetControlCount() - 1);
    obj->SetX(in.Int());
    obj->SetY(in.Int());
    const int width = in.Int();
    const int height = in.Int();
    obj->SetSize(width, height);
    obj->SetID(in.Int());
    obj->SetZOrder(in.Int());
    obj->SetSolidBackground(in.Bool());
    obj->SetShowBorder(in.Bool());
    obj->SetBackColor(in.Int());
    obj->SetBorderColor(in.Int());
    obj->SetBorderWidth(in.Int());
    obj->SetPaddingX(in.Int());
    obj->SetPaddingY(in.Int());
}

static void ReadGUI(DataIn &in, GUIMain *gui)
{
    if (in.Bool()) // normal gui
    {
        gui->SetX(in.Int());
        gui->SetY(in.Int());
        gui->SetWidth(in.Int());
        gui->SetHeight(in.Int());
        gui->SetClickable(in.Bool());
        gui->SetVisible(in.Bool());
        gui->SetPopupAtY(in.Int());
        gui->SetPopupStyle(static_cast<Common::GUIPopupStyle>(in.Int()));
        gui->SetZOrder(in.Int());
        gui->SetFgColor(in.Int());
        gui->SetTransparencyAsPercentage(in.Int());
    }
    else
    {
        gui->SetWidth(in.Int());
        gui->SetHeight(in.Int());
        gui->SetTextWindow(true);
        gui->SetPopupStyle(Common::kGUIPopupModal);
        gui->SetPadding(in.Int());
        gui->SetFgColor(in.Int());
    }
    gui->SetBgColor(in.Int());
    gui->SetBgImage(in.Int());

    gui->RemoveAllControls();
    const int control_count = in.Int();
    for (int i = 0; i < control_count; ++i)
        ReadControl(in, gui);

    AGS::Common::GUIRefCollection guictrl_refs(guibuts, guiinv, guilabels, guilist, guislider, guitext);
    gui->RebuildArray(guictrl_refs);
}

AGSAPI bool AgsNative_DrawGUI(PaintContext *hdc, int x, int y, const void *data, int length,
    int resolution_factor, float scale, int ctrl_trans, int selected_control)
{
    return Guard([=] {
        guibuts.clear();
        guilabels.clear();
        guitext.clear();
        guilist.clear();
        guislider.clear();
        guiinv.clear();

        AGS::Common::GUI::DataVersion = kGameVersion_Current;
        AGS::Common::GUI::GameGuiVersion = kGuiVersion_Current;
        AGS::Common::GUI::Context.Spriteset = &spriteset;

        DataIn in(data, length);
        ReadGUI(in, &tempgui);
        // Add dummy items to all listboxes, let user preview the fonts
        for (auto &lb : guilist)
        {
            lb.AddItem("Sample selected");
            lb.AddItem("Sample item");
            lb.SetSelectedItem(0);
        }
        // Set dummy text to all textboxes, let user preview the fonts
        for (auto &tb : guitext)
            tb.SetText("Text Box Contents");

        tempgui.SetHighlightControl(selected_control);
        drawGUIAt(hdc, x, y, -1, -1, -1, -1, resolution_factor, scale, ctrl_trans);
    });
}

//-----------------------------------------------------------------------------
// Rooms
//-----------------------------------------------------------------------------

static void WriteProperties(const StringIMap &props)
{
    data_out.Int(static_cast<int>(props.size()));
    for (const auto &prop : props)
    {
        data_out.Str(prop.first);
        data_out.Str(prop.second);
    }
}

static void ReadProperties(DataIn &in, StringIMap &props)
{
    props.clear();
    const int count = in.Int();
    for (int i = 0; i < count; ++i)
    {
        const AGSString name = in.Str();
        props[name] = AGS::Common::StrUtil::Unescape(in.Str());
    }
}

static void WriteCommandList(const InteractionCommandList *list)
{
    data_out.Int(static_cast<int>(list->Cmds.size()));
    for (const auto &cmd : list->Cmds)
    {
        data_out.Int(cmd.Type);
        for (int i = 0; i < MAX_ACTION_ARGS; ++i)
            data_out.Int(cmd.Data[i].Value);
        data_out.Str((cmd.Type >= 0 && cmd.Type < NUM_ACTION_TYPES) ? actions[cmd.Type].textscript : "");
        data_out.Bool(cmd.Children != nullptr);
        if (cmd.Children)
            WriteCommandList(cmd.Children.get());
    }
}

// Writes either old-style interaction commands, or a list of script functions
static void WriteInteractions(const Interaction *inter)
{
    data_out.Bool(true);
    data_out.Int(inter ? static_cast<int>(inter->Events.size()) : 0);
    if (!inter)
        return;
    for (const auto &evt : inter->Events)
    {
        data_out.Bool(evt.Response != nullptr);
        if (evt.Response)
            WriteCommandList(evt.Response.get());
    }
}

static void WriteInteractions(const InteractionEvents *inter)
{
    data_out.Bool(false);
    data_out.Str(inter ? inter->ScriptModule : AGSString());
    data_out.Int(inter ? static_cast<int>(inter->Events.size()) : 0);
    if (!inter)
        return;
    for (const auto &evt : inter->Events)
        data_out.Str(evt.FunctionName);
}

template <typename TObject>
static void WriteInteractions(const TObject &obj, bool old_style)
{
    if (old_style)
        WriteInteractions(obj.Interaction.get());
    else
        WriteInteractions(obj.EventHandlers.get());
}

static std::unique_ptr<InteractionEvents> ReadInteractions(DataIn &in)
{
    std::unique_ptr<InteractionEvents> inter(new InteractionEvents());
    inter->ScriptModule = in.Str();
    const int count = in.Int();
    for (int i = 0; i < count; ++i)
        inter->Events.push_back(in.Str());
    return inter;
}

static void WriteRoom(const RoomStruct &rs)
{
    const bool old_inter = rs.DataVersion < kRoomVersion_300a;
    data_out.Clear();
    const auto enc_opt = rs.StrOptions.find("textencoding");
    data_out.Int(enc_opt != rs.StrOptions.end() ? enc_opt->second.ToInt() : -1);

    data_out.Int(rs.GameID);
    data_out.Int(rs.Edges.Bottom);
    data_out.Int(rs.Edges.Left);
    data_out.Int(rs.Options.MusicVolume);
    data_out.Int(rs.Options.PlayerView);
    data_out.Int(rs.Options.StartupMusic);
    data_out.Int(rs.Edges.Right);
    data_out.Bool(rs.Options.SaveLoadDisabled == 0);
    data_out.Bool(rs.Options.PlayerCharOff == 0);
    data_out.Int(rs.Edges.Top);
    data_out.Int(rs.Width);
    data_out.Int(rs.Height);
    const AGSBitmap *bg = rs.GetBackgroundImage(0);
    data_out.Int(bg ? bg->GetColorDepth() : 0);
    data_out.Int(rs.BgAnimSpeed);
    data_out.Bool((rs.Options.Flags & kRoomFlag_BkgFrameLocked) == 0);
    data_out.Int(static_cast<int>(rs.BgFrameCount));
    data_out.Int(rs.GetLegacyResolution());
    data_out.Int(rs.MaskResolution);

    data_out.Int(static_cast<int>(rs.LocalVariables.size()));
    for (const auto &var : rs.LocalVariables)
    {
        data_out.Str(var.Name);
        data_out.Int(var.Value);
    }

    data_out.Int(static_cast<int>(rs.MessageCount));
    for (size_t i = 0; i < rs.MessageCount; ++i)
    {
        data_out.Str(rs.Messages[i]);
        data_out.Int(rs.MessageInfos[i].DisplayAs);
        data_out.Bool((rs.MessageInfos[i].Flags & MSG_DISPLAYNEXT) != 0);
        data_out.Bool((rs.MessageInfos[i].Flags & MSG_TIMELIMIT) != 0);
    }

    data_out.Int(static_cast<int>(rs.Objects.size()));
    for (const auto &obj : rs.Objects)
    {
        data_out.Int(obj.Sprite);
        data_out.Int(AGS::Common::GfxDef::LegacyTrans255ToTrans100(obj.Transparency));
        data_out.Int(obj.X);
        data_out.Int(obj.Y);
        data_out.Bool(obj.IsOn != 0);
        data_out.Bool((obj.Flags & OBJF_NOINTERACT) == 0);
        data_out.Int(obj.Baseline);
        data_out.Bool((obj.Flags & OBJF_SOLID) != 0);
        data_out.Int(obj.BlockingRect.Left);
        data_out.Int(obj.BlockingRect.Top);
        data_out.Int(obj.BlockingRect.GetWidth());
        data_out.Int(obj.BlockingRect.GetHeight());
        data_out.Str(obj.ScriptName);
        data_out.Str(obj.Name);
        data_out.Bool((obj.Flags & OBJF_USEROOMSCALING) != 0);
        data_out.Bool((obj.Flags & OBJF_USEREGIONTINTS) != 0);
        WriteProperties(obj.Properties);
        WriteInteractions(obj, old_inter);
    }

    data_out.Int(static_cast<int>(rs.HotspotCount));
    for (size_t i = 0; i < rs.HotspotCount; ++i)
    {
        const auto &hotspot = rs.Hotspots[i];
        data_out.Str(hotspot.Name);
        data_out.Str(hotspot.ScriptName);
        data_out.Int(hotspot.WalkTo.X);
        data_out.Int(hotspot.WalkTo.Y);
        WriteProperties(hotspot.Properties);
        WriteInteractions(hotspot, old_inter);
    }

    data_out.Int(MAX_WALK_AREAS);
    for (size_t i = 0; i < MAX_WALK_AREAS; ++i)
    {
        data_out.Int(rs.WalkAreas[i].PlayerView);
        data_out.Bool(rs.WalkAreas[i].ScalingNear != NOT_VECTOR_SCALED);
        data_out.Int(rs.WalkAreas[i].ScalingFar + 100);
        data_out.Int(rs.WalkAreas[i].ScalingNear + 100);
    }

    data_out.Int(MAX_WALK_BEHINDS);
    for (size_t i = 0; i < MAX_WALK_BEHINDS; ++i)
        data_out.Int(rs.WalkBehinds[i].Baseline);

    data_out.Int(MAX_ROOM_REGIONS);
    for (size_t i = 0; i < MAX_ROOM_REGIONS; ++i)
    {
        data_out.Int(rs.GetRegionLightLevel(i) + 100);
        data_out.Bool(rs.HasRegionTint(i));
        data_out.Int(rs.Regions[i].Tint);
        data_out.Int(rs.GetRegionTintLuminance(i));
        WriteInteractions(rs.Regions[i], old_inter);
    }

    WriteProperties(rs.Properties);
    WriteInteractions(rs, old_inter);
}

static void ReadRoom(DataIn &in, RoomStruct &rs)
{
    rs.SetLegacyResolution(static_cast<AGS::Common::RoomResolutionType>(in.Int()));
    rs.MaskResolution = in.Int();
    rs.GameID = in.Int();
    rs.Edges.Bottom = in.Int();
    rs.Edges.Left = in.Int();
    rs.Options.MusicVolume = static_cast<RoomVolumeMod>(in.Int());
    rs.Options.PlayerView = in.Int();
    rs.Options.StartupMusic = 0; // [OBSOLETE]
    rs.Edges.Right = in.Int();
    rs.Options.SaveLoadDisabled = false; // [OBSOLETE]
    rs.Options.PlayerCharOff = in.Bool() ? 0 : 1;
    rs.Edges.Top = in.Int();
    rs.Width = in.Int();
    rs.Height = in.Int();
    // NOTE: should not set BgFrameCount here, it's added by adding background images
    rs.BgAnimSpeed = in.Int();
    rs.Options.Flags = in.Bool() ? 0 : kRoomFlag_BkgFrameLocked;

    rs.MessageCount = in.Int();
    if (rs.MessageCount > MAX_MESSAGES)
        throw std::runtime_error("Too many room messages.");
    for (size_t i = 0; i < rs.MessageCount; ++i)
    {
        rs.Messages[i] = AGS::Common::StrUtil::Unescape(in.Str());
        rs.MessageInfos[i].DisplayAs = in.Int();
        rs.MessageInfos[i].Flags = 0;
        if (in.Bool()) rs.MessageInfos[i].Flags |= MSG_DISPLAYNEXT;
        if (in.Bool()) rs.MessageInfos[i].Flags |= MSG_TIMELIMIT;
    }

    rs.Objects.resize(in.Int());
    for (auto &obj : rs.Objects)
    {
        obj.ScriptName = in.Str();
        obj.Sprite = in.Int();
        obj.Transparency = AGS::Common::GfxDef::Trans100ToLegacyTrans255(in.Int());
        obj.X = in.Int();
        obj.Y = in.Int();
        obj.IsOn = in.Bool();
        obj.Baseline = in.Int();
        obj.Name = AGS::Common::StrUtil::Unescape(in.Str());
        obj.Flags = 0;
        if (in.Bool()) obj.Flags |= OBJF_USEROOMSCALING;
        if (in.Bool()) obj.Flags |= OBJF_USEREGIONTINTS;
        if (!in.Bool()) obj.Flags |= OBJF_NOINTERACT;
        if (in.Bool()) obj.Flags |= OBJF_SOLID;
        const int x = in.Int();
        const int y = in.Int();
        const int width = in.Int();
        const int height = in.Int();
        obj.BlockingRect = RectWH(x, y, width, height);
        ReadProperties(in, obj.Properties);
        obj.EventHandlers = ReadInteractions(in);
    }

    rs.HotspotCount = in.Int();
    if (rs.HotspotCount > MAX_ROOM_HOTSPOTS)
        throw std::runtime_error("Too many room hotspots.");
    for (size_t i = 0; i < rs.HotspotCount; ++i)
    {
        auto &hotspot = rs.Hotspots[i];
        hotspot.Name = AGS::Common::StrUtil::Unescape(in.Str());
        hotspot.ScriptName = in.Str();
        hotspot.WalkTo.X = in.Int();
        hotspot.WalkTo.Y = in.Int();
        ReadProperties(in, hotspot.Properties);
        hotspot.EventHandlers = ReadInteractions(in);
    }

    rs.WalkAreaCount = in.Int();
    if (rs.WalkAreaCount > MAX_WALK_AREAS)
        throw std::runtime_error("Too many walkable areas.");
    for (size_t i = 0; i < rs.WalkAreaCount; ++i)
    {
        rs.WalkAreas[i].PlayerView = in.Int();
        const bool continuous = in.Bool();
        rs.WalkAreas[i].ScalingFar = in.Int() - 100;
        const int scaling_near = in.Int() - 100;
        rs.WalkAreas[i].ScalingNear = continuous ? scaling_near : NOT_VECTOR_SCALED;
    }

    rs.WalkBehindCount = in.Int();
    if (rs.WalkBehindCount > MAX_WALK_BEHINDS)
        throw std::runtime_error("Too many walk-behinds.");
    for (size_t i = 0; i < rs.WalkBehindCount; ++i)
        rs.WalkBehinds[i].Baseline = in.Int();

    rs.RegionCount = in.Int();
    if (rs.RegionCount > MAX_ROOM_REGIONS)
        throw std::runtime_error("Too many room regions.");
    for (size_t i = 0; i < rs.RegionCount; ++i)
    {
        rs.Regions[i].Tint = in.Int();
        rs.Regions[i].Light = in.Int();
        rs.Regions[i].EventHandlers = ReadInteractions(in);
    }

    ReadProperties(in, rs.Properties);
    rs.EventHandlers = ReadInteractions(in);

    // Encoding hint
    rs.StrOptions["textencoding"].Format("%d", in.Int());
}

// Loads the room file. If it is loaded for editing, then this uses the global room object,
// otherwise creates a temporary one; the latter does not affect the editor's state.
AGSAPI RoomStruct *AgsNative_LoadRoom(const char *filename, int number, bool for_editing)
{
    RoomStruct *room = nullptr;
    Guard([&] {
        std::unique_ptr<RoomStruct> temp_room(for_editing ? nullptr : new RoomStruct());
        RoomStruct *rs = for_editing ? &thisroom : temp_room.get();
        const AGSString error = load_room_file(*rs, filename);
        if (!error.IsEmpty())
            throw std::runtime_error(error.GetCStr());
        if (for_editing)
        {
            RoomTools->loaded_room_number = number;
            clear_undo_buffer();
        }
        WriteRoom(*rs);
        temp_room.release();
        room = rs;
    });
    return room;
}

AGSAPI void AgsNative_FreeRoom(RoomStruct *room)
{
    if (room == &thisroom)
        thisroom.Free();
    else
        delete room;
}

// Saves the room into the file; if the room object is not provided, then creates one with default images
AGSAPI bool AgsNative_SaveRoom(RoomStruct *room, const char *filename, const void *data, int length,
    const PScript *script, int background_count)
{
    return Guard([=] {
        DataIn in(data, length);
        if (room)
        {
            ReadRoom(in, *room);
            if (script)
                room->CompiledScript = *script;
            save_room_file(*room, filename);
            return;
        }

        RoomStruct rs;
        ReadRoom(in, rs);
        if (script)
            rs.CompiledScript = *script;
        for (int i = 0; i < background_count; ++i)
            rs.SetBackgroundImage(i, std::unique_ptr<AGSBitmap>(
                BitmapHelper::CreateClearBitmap(rs.Width, rs.Height, thisgame.color_depth * 8)));
        const int mask_width = rs.Width / rs.MaskResolution;
        const int mask_height = rs.Height / rs.MaskResolution;
        rs.WalkAreaMask.reset(BitmapHelper::CreateClearBitmap(mask_width, mask_height, 8));
        rs.HotspotMask.reset(BitmapHelper::CreateClearBitmap(mask_width, mask_height, 8));
        rs.RegionMask.reset(BitmapHelper::CreateClearBitmap(mask_width, mask_height, 8));
        rs.WalkBehindMask.reset(BitmapHelper::CreateClearBitmap(rs.Width, rs.Height, 8));
        save_room_file(rs, filename);
    });
}

AGSAPI int AgsNative_GetLoadedRoomNumber() { return RoomTools->loaded_room_number; }

AGSAPI bool AgsNative_LoadRoomScript(const char *filename, bool *has_script)
{
    return Guard([=] {
        *has_script = false;
        AGSString script_text;
        AGS::Common::RoomDataSource src;
        AGS::Common::HRoomFileError err = OpenRoomFile(filename, src);
        if (err)
        {
            err = AGS::Common::ExtractScriptText(script_text, std::move(src.InputStream), src.DataVersion);
            if (err.HasError() && err->Code() == AGS::Common::kRoomFileErr_BlockNotFound)
                return; // simply did not find the script text
        }
        if (!err)
            quit(AGSString::FromFormat("Unable to load room script source from '%s', error was:\r\n%s",
                filename, err->FullMessage().GetCStr()));
        *has_script = true;
        data_out.Clear();
        data_out.Str(script_text);
    });
}

AGSAPI bool AgsNative_DrawRoomBackground(PaintContext *hdc, RoomStruct *room, int x, int y, int bgnum,
    float scale, int mask_type, int selected_area, int mask_transparency)
{
    return Guard([=] { draw_room_background(room, hdc, x, y, bgnum, scale, mask_type, selected_area, mask_transparency); });
}

AGSAPI bool AgsNative_ImportBackground(RoomStruct *room, int bgnum, const ManagedBitmap *bmp, bool exact_palette,
    bool share_palette, int width, int height, int resolution, int mask_resolution)
{
    return Guard([=] {
        if (bgnum < 0 || bgnum >= MAX_ROOM_BGFRAMES)
            throw std::runtime_error("Invalid background number " + std::to_string(bgnum));

        RGB oldpale[256];
        AGSBitmap *newbg = CreateBlockFromBitmap(*bmp, oldpale, true, false, false, false).release();
        room->Width = width;
        room->Height = height;
        const bool resolution_changed = (room->GetLegacyResolution() != resolution);
        room->SetLegacyResolution(static_cast<AGS::Common::RoomResolutionType>(resolution));
        room->MaskResolution = mask_resolution;
        room->SetBackgroundImage(bgnum, std::unique_ptr<AGSBitmap>(newbg));

        if (newbg->GetColorDepth() == 8)
        {
            AGS::Common::RoomBgFrame &bg_frame = room->BgFrames[bgnum];
            for (int i = 0; i < 256; ++i)
            {
                // make sure it maps to locked cols properly
                if (thisgame.paluses[i] == PAL_LOCKED)
                    bg_frame.Palette[i] = palette[i];
            }

            // sharing palette with main background - so copy it across
            if (share_palette)
            {
                memcpy(&bg_frame.Palette[0], &palette[0], sizeof(RGB) * 256);
                bg_frame.IsPaletteShared = 1;
                if (static_cast<size_t>(bgnum) >= room->BgFrameCount - 1)
                    room->BgFrames[0].IsPaletteShared = 1;

                if (!exact_palette)
                {
                    AGS::Common::BitmapData bm_data = newbg->GetBitmapData();
                    PaletteOp::Remap(bm_data, oldpale, palette, false);
                }
            }
            else
            {
                bg_frame.IsPaletteShared = 0;
                remap_background(newbg, oldpale, bg_frame.Palette, exact_palette);
            }

            copy_room_palette_to_global_palette(*room);
        }

        // if size or resolution has changed, reset masks
        if ((newbg->GetWidth() != room->WalkBehindMask->GetWidth()) ||
            (newbg->GetHeight() != room->WalkBehindMask->GetHeight()) ||
            (room->Width != room->WalkBehindMask->GetWidth()) || resolution_changed)
        {
            const int mask_width = room->Width / room->MaskResolution;
            const int mask_height = room->Height / room->MaskResolution;
            room->WalkAreaMask.reset(BitmapHelper::CreateClearBitmap(mask_width, mask_height, 8));
            room->HotspotMask.reset(BitmapHelper::CreateClearBitmap(mask_width, mask_height, 8));
            room->RegionMask.reset(BitmapHelper::CreateClearBitmap(mask_width, mask_height, 8));
            room->WalkBehindMask.reset(BitmapHelper::CreateClearBitmap(room->Width, room->Height, 8));
        }
    });
}

AGSAPI void AgsNative_GetBackgroundInfo(RoomStruct *room, int *bg_count, int *color_depth)
{
    *bg_count = static_cast<int>(room->BgFrameCount);
    *color_depth = room->BgImages[0] ? room->BgImages[0]->GetColorDepth() : 0;
}

AGSAPI void AgsNative_DeleteBackground(RoomStruct *room, int bgnum)
{
    if (bgnum >= 0 && static_cast<size_t>(bgnum) < room->BgFrameCount)
        room->DeleteBackground(bgnum);
}

AGSAPI bool AgsNative_GetBackground(RoomStruct *room, int bgnum)
{
    return Guard([=] { WriteBitmap(room->GetBackgroundImage(bgnum), false); });
}

AGSAPI bool AgsNative_GetBackground32(RoomStruct *room, int bgnum, int width, int height)
{
    return Guard([=] { WriteBitmap32(room->GetBackgroundImage(bgnum), width, height, false); });
}

AGSAPI void AgsNative_AdjustRoomResolution(RoomStruct *room)
{
    AGS::Common::UpscaleRoomBackground(room, thisgame.IsLegacyHiRes());
}

AGSAPI void AgsNative_AdjustRoomMasks(RoomStruct *room, int mask_resolution)
{
    room->MaskResolution = mask_resolution;
    AGS::Common::FixRoomMasks(room);
}

AGSAPI void AgsNative_DrawLineOntoMask(RoomStruct *room, int mask, int x1, int y1, int x2, int y2, int color)
{
    draw_line_onto_mask(room, mask, x1, y1, x2, y2, color);
}

AGSAPI void AgsNative_DrawRectOntoMask(RoomStruct *room, int mask, int x1, int y1, int x2, int y2, int color)
{
    draw_filled_rect_onto_mask(room, mask, x1, y1, x2, y2, color);
}

AGSAPI void AgsNative_DrawFillOntoMask(RoomStruct *room, int mask, int x, int y, int color)
{
    draw_fill_onto_mask(room, mask, x, y, color);
}

AGSAPI int AgsNative_GetMaskPixel(RoomStruct *room, int mask, int x, int y) { return get_mask_pixel(room, mask, x, y); }

AGSAPI bool AgsNative_ImportMask(RoomStruct *room, int mask_type, const ManagedBitmap *bmp)
{
    return Guard([=] {
        RGB oldpale[256];
        const auto image = CreateBlockFromBitmap(*bmp, oldpale, false, false, false, false);
        AGSBitmap *mask = room->GetMask(static_cast<RoomAreaMask>(mask_type));
        // allow them to import a double-size or half-size mask, adjust it as appropriate
        if (mask->GetWidth() != image->GetWidth())
            mask->StretchBlt(image.get(), RectWH(0, 0, image->GetWidth(), image->GetHeight()),
                RectWH(0, 0, mask->GetWidth(), mask->GetHeight()));
        else
            mask->Blit(image.get(), 0, 0, 0, 0, image->GetWidth(), image->GetHeight());
        validate_mask(mask, get_mask_name(static_cast<RoomAreaMask>(mask_type)),
            (mask_type == kRoomAreaHotspot) ? MAX_ROOM_HOTSPOTS : MAX_WALK_AREAS);
    });
}

AGSAPI bool AgsNative_ExportMask(RoomStruct *room, int mask)
{
    return Guard([=] { WriteBitmap(room->GetMask(static_cast<RoomAreaMask>(mask)), false); });
}

AGSAPI void AgsNative_CreateUndoBuffer(RoomStruct *room, int mask) { create_undo_buffer(room, mask); }
AGSAPI bool AgsNative_DoesUndoBufferExist() { return does_undo_buffer_exist(); }
AGSAPI void AgsNative_ClearUndoBuffer() { clear_undo_buffer(); }
AGSAPI void AgsNative_RestoreFromUndoBuffer(RoomStruct *room, int mask) { restore_from_undo_buffer(room, mask); }
AGSAPI void AgsNative_SetGreyedOutMasksEnabled(bool enabled) { enable_greyed_out_masks = enabled; }
AGSAPI void AgsNative_CreateBuffer(int width, int height) { CreateBuffer(width, height); }

AGSAPI bool AgsNative_DrawSpriteToBuffer(int slot, int x, int y, float scale)
{
    return Guard([=] { DrawSpriteToBuffer(slot, x, y, scale); });
}

AGSAPI bool AgsNative_RenderBuffer(PaintContext *hdc)
{
    return Guard([=] { RenderBufferToHDC(hdc); });
}

//-----------------------------------------------------------------------------
// Templates
//-----------------------------------------------------------------------------

AGSAPI bool AgsNative_LoadTemplateFile(const char *filename, bool is_room)
{
    AGSString description;
    std::vector<char> icon;
    if (!load_template_file(filename, description, icon, is_room))
        return false;
    data_out.Clear();
    data_out.Str(description);
    data_out.Bytes(icon.data(), icon.size());
    return true;
}

AGSAPI bool AgsNative_ExtractTemplateFiles(const char *filename)
{
    return Guard([=] { ThrowOnError(extract_template_files(filename)); });
}

AGSAPI bool AgsNative_ExtractRoomTemplateFiles(const char *filename, int room_number)
{
    return Guard([=] { ThrowOnError(extract_room_template_files(filename, room_number)); });
}

//-----------------------------------------------------------------------------
// Script compiler
//-----------------------------------------------------------------------------

AGSAPI void AgsNative_GetScriptExtensions()
{
    std::vector<std::string> exts;
    ccGetExtensions(exts);
    data_out.Clear();
    data_out.Int(static_cast<int>(exts.size()));
    for (const auto &ext : exts)
        data_out.Str(ext.c_str());
}

// Compiles the script; the texts are script headers followed by the script's body.
// Returns null in case of a compilation error.
AGSAPI PScript *AgsNative_CompileScript(const char *name, const void *data, int length, uint64_t options,
    const char *editor_version)
{
    PScript *result = nullptr;
    const bool success = Guard([&] {
        DataIn in(data, length);
        std::vector<AGSString> texts(in.Int());
        for (auto &text : texts)
            text = in.Str();

        ccRemoveDefaultHeaders();
        for (size_t i = 0; i + 1 < texts.size(); ++i)
        {
            if (ccAddDefaultHeader(texts[i].GetCStr(), "Header"))
                throw std::runtime_error("Too many scripts in game");
        }

        ccSetSoftwareVersion(editor_version);
        for (uint64_t opt_bit = 1; opt_bit <= SCOPT_HIGHEST; opt_bit <<= 1)
            ccSetOption(opt_bit, (options & opt_bit) != 0);

        std::unique_ptr<ccScript> script(ccCompileText(texts.back().GetCStr(), name));
        data_out.Clear();
        if (!script || cc_has_error())
        {
            const auto &error = cc_get_error();
            data_out.Str(error.ErrorString);
            data_out.Str(ccCurScriptName);
            data_out.Int(error.Line);
            return;
        }
        result = new PScript(script.release());
    });
    if (!success)
    {
        data_out.Clear();
        data_out.Str(last_error.c_str());
        data_out.Str("");
        data_out.Int(0);
    }
    return result;
}

AGSAPI void AgsNative_FreeScript(PScript *script) { delete script; }

AGSAPI bool AgsNative_WriteScript(const PScript *script)
{
    return Guard([=] {
        const ccScript *cs = script->get();
        std::string buf;
        const auto put_int = [&buf](int32_t v) { buf.append(reinterpret_cast<const char*>(&v), sizeof(v)); };
        buf.append(scfilesig, 4);
        put_int(SCOM_VERSION_CURRENT);
        put_int(cs->globaldata.size());
        put_int(cs->code.size());
        put_int(cs->strings.size());
        buf.append(cs->globaldata.begin(), cs->globaldata.end());
        for (const auto code : cs->code)
            put_int(code);
        buf.append(cs->strings.begin(), cs->strings.end());
        put_int(cs->fixups.size());
        buf.append(cs->fixuptypes.begin(), cs->fixuptypes.begin() + cs->fixups.size());
        for (const auto fixup : cs->fixups)
            put_int(fixup);
        put_int(cs->imports.size());
        for (const auto &import : cs->imports)
            buf.append(import.c_str(), import.size() + 1);
        put_int(cs->exports.size());
        for (size_t i = 0; i < cs->exports.size(); ++i)
        {
            buf.append(cs->exports[i].c_str(), cs->exports[i].size() + 1);
            put_int(cs->export_addr[i]);
        }
        put_int(cs->sectionNames.size());
        for (size_t i = 0; i < cs->sectionNames.size(); ++i)
        {
            buf.append(cs->sectionNames[i].c_str(), cs->sectionNames[i].size() + 1);
            put_int(cs->sectionOffsets[i]);
        }
        put_int(ENDFILESIG);
        data_out.Clear();
        data_out.Bytes(buf.data(), buf.size());
    });
}

//-----------------------------------------------------------------------------
// INI files
//-----------------------------------------------------------------------------

AGSAPI bool AgsNative_ReadIniFile(const char *filename)
{
    AGS::Common::ConfigTree cfg;
    if (!AGS::Common::IniUtil::Read(filename, cfg))
        return false;
    data_out.Clear();
    data_out.Int(static_cast<int>(cfg.size()));
    for (const auto &section : cfg)
    {
        data_out.Str(section.first);
        data_out.Int(static_cast<int>(section.second.size()));
        for (const auto &item : section.second)
        {
            data_out.Str(item.first);
            data_out.Str(item.second);
        }
    }
    return true;
}

AGSAPI bool AgsNative_WriteIniFile(const char *filename, const void *data, int length, bool merge)
{
    return Guard([=] {
        DataIn in(data, length);
        AGS::Common::ConfigTree cfg;
        const int section_count = in.Int();
        for (int i = 0; i < section_count; ++i)
        {
            const AGSString name = in.Str();
            AGS::Common::StringOrderMap section;
            const int item_count = in.Int();
            for (int j = 0; j < item_count; ++j)
            {
                const AGSString key = in.Str();
                section[key] = in.Str();
            }
            cfg[name] = std::move(section);
        }

        if (merge)
            AGS::Common::IniUtil::Merge(filename, cfg);
        else
            AGS::Common::IniUtil::Write(filename, cfg);
    });
}

#include "gameimport.inl"
#include "constants.inl"
