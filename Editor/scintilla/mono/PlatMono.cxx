// Scintilla platform layer for the AGS Editor running under Mono
/** @file PlatMono.cxx
 ** Implementation of platform facilities on top of cairo and pango.
 **/

#include <cstddef>
#include <cstdlib>
#include <cstdio>
#include <cstdarg>
#include <cstring>
#include <cmath>

#include <string>
#include <vector>
#include <map>
#include <algorithm>
#include <memory>

#include <dlfcn.h>

#include <pango/pangocairo.h>

#include "Platform.h"

#include "Scintilla.h"
#include "XPM.h"
#include "UniConversion.h"

#include "PlatMono.h"

using namespace Scintilla;

namespace {

constexpr double pi = 3.14159265358979323846;

int logPixelsY = 96;

MonoWindow *WindowFromID(WindowID wid) noexcept {
	return static_cast<MonoWindow *>(wid);
}

/// Pango objects are expensive to make, so each font keeps one layout for all its text.
class FontMono {
	PangoFontDescription *description;
	PangoLayout *layout;
	bool averageKnown = false;
	XYPOSITION averageWidth = 1;
public:
	XYPOSITION size;
	XYPOSITION ascent = 1;
	XYPOSITION descent = 1;

	explicit FontMono(const PangoFontDescription *description_) :
		description(pango_font_description_copy(description_)) {
		size = static_cast<XYPOSITION>(pango_font_description_get_size(description)) / PANGO_SCALE;

		PangoContext *context = pango_font_map_create_context(pango_cairo_font_map_get_default());
		// Whole pixel advances keep the text sharp and the columns aligned
		cairo_font_options_t *options = cairo_font_options_create();
		cairo_font_options_set_hint_metrics(options, CAIRO_HINT_METRICS_ON);
		pango_cairo_context_set_font_options(context, options);
		cairo_font_options_destroy(options);

		layout = pango_layout_new(context);
		pango_layout_set_font_description(layout, description);
		pango_layout_set_single_paragraph_mode(layout, TRUE);
		pango_layout_set_auto_dir(layout, FALSE);

		PangoFontMetrics *metrics = pango_context_get_metrics(context, description, nullptr);
		ascent = static_cast<XYPOSITION>(PANGO_PIXELS_CEIL(pango_font_metrics_get_ascent(metrics)));
		descent = static_cast<XYPOSITION>(PANGO_PIXELS_CEIL(pango_font_metrics_get_descent(metrics)));
		pango_font_metrics_unref(metrics);
		g_object_unref(context);
	}
	FontMono(const FontMono &) = delete;
	FontMono &operator=(const FontMono &) = delete;
	~FontMono() {
		g_object_unref(layout);
		pango_font_description_free(description);
	}

	const PangoFontDescription *Description() const noexcept {
		return description;
	}

	PangoLayout *Layout(std::string_view text) {
		pango_layout_set_text(layout, text.data(), static_cast<int>(text.length()));
		return layout;
	}

	XYPOSITION Width(std::string_view text) {
		PangoRectangle logical {};
		pango_layout_line_get_extents(pango_layout_get_line_readonly(Layout(text), 0), nullptr, &logical);
		return static_cast<XYPOSITION>(logical.width) / PANGO_SCALE;
	}

	XYPOSITION AverageWidth() {
		if (!averageKnown) {
			constexpr std::string_view letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
			averageWidth = std::max(1.0f, std::round(Width(letters) / letters.length()));
			averageKnown = true;
		}
		return averageWidth;
	}
};

FontMono *FontFromFont(const Font &font) noexcept {
	return static_cast<FontMono *>(font.GetID());
}

std::string UTF8FromBytes(const char *s, int len) {
	std::string utf8;
	for (int i = 0; i < len; i++) {
		const unsigned char ch = s[i];
		if (ch < 0x80) {
			utf8.push_back(ch);
		} else {
			utf8.push_back(static_cast<char>(0xC0 | (ch >> 6)));
			utf8.push_back(static_cast<char>(0x80 | (ch & 0x3F)));
		}
	}
	return utf8;
}

class SurfaceMono : public Surface {
	cairo_t *cr = nullptr;
	int x = 0;
	int y = 0;
	ColourDesired pen;
	bool unicodeMode = false;

	void SetColour(ColourDesired colour, int alpha = 255) {
		cairo_set_source_rgba(cr, colour.GetRedComponent(), colour.GetGreenComponent(),
			colour.GetBlueComponent(), alpha / 255.0);
	}
	void PathRectangle(PRectangle rc) {
		// Whole pixels, or else there would be seams between neighbouring areas
		const double left = std::floor(rc.left);
		const double top = std::floor(rc.top);
		cairo_rectangle(cr, left, top, std::floor(rc.right) - left, std::floor(rc.bottom) - top);
	}
	/// Path running through the centres of the outermost pixels of a rectangle
	void PathOutline(PRectangle rc, double radius) {
		const double left = std::floor(rc.left) + 0.5;
		const double top = std::floor(rc.top) + 0.5;
		const double right = std::floor(rc.right) - 0.5;
		const double bottom = std::floor(rc.bottom) - 0.5;
		radius = std::min(radius, std::min(right - left, bottom - top) / 2.0);
		cairo_new_path(cr);
		if (radius <= 0.0) {
			cairo_rectangle(cr, left, top, right - left, bottom - top);
			return;
		}
		cairo_arc(cr, right - radius, top + radius, radius, -pi / 2.0, 0.0);
		cairo_arc(cr, right - radius, bottom - radius, radius, 0.0, pi / 2.0);
		cairo_arc(cr, left + radius, bottom - radius, radius, pi / 2.0, pi);
		cairo_arc(cr, left + radius, top + radius, radius, pi, pi * 1.5);
		cairo_close_path(cr);
	}
	void FillAndStroke(ColourDesired fore, ColourDesired back) {
		SetColour(back);
		cairo_fill_preserve(cr);
		SetColour(fore);
		cairo_stroke(cr);
	}
	void DrawTextAt(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len, ColourDesired fore);
	XYPOSITION WidthFor(FontMono *font, const char *s, int len) {
		return unicodeMode ? font->Width(std::string_view(s, len)) : font->Width(UTF8FromBytes(s, len));
	}

public:
	SurfaceMono() noexcept = default;
	~SurfaceMono() override {
		SurfaceMono::Release();
	}

	void Init(WindowID wid) override;
	void Init(SurfaceID sid, WindowID wid) override;
	void InitPixMap(int width, int height, Surface *surface_, WindowID wid) override;

	void Release() override;
	bool Initialised() override;
	void PenColour(ColourDesired fore) override;
	int LogPixelsY() override;
	int DeviceHeightFont(int points) override;
	void MoveTo(int x_, int y_) override;
	void LineTo(int x_, int y_) override;
	void Polygon(Point *pts, size_t npts, ColourDesired fore, ColourDesired back) override;
	void RectangleDraw(PRectangle rc, ColourDesired fore, ColourDesired back) override;
	void FillRectangle(PRectangle rc, ColourDesired back) override;
	void FillRectangle(PRectangle rc, Surface &surfacePattern) override;
	void RoundedRectangle(PRectangle rc, ColourDesired fore, ColourDesired back) override;
	void AlphaRectangle(PRectangle rc, int cornerSize, ColourDesired fill, int alphaFill,
		ColourDesired outline, int alphaOutline, int flags) override;
	void GradientRectangle(PRectangle rc, const std::vector<ColourStop> &stops, GradientOptions options) override;
	void DrawRGBAImage(PRectangle rc, int width, int height, const unsigned char *pixelsImage) override;
	void Ellipse(PRectangle rc, ColourDesired fore, ColourDesired back) override;
	void Copy(PRectangle rc, Point from, Surface &surfaceSource) override;

	void DrawTextNoClip(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len, ColourDesired fore, ColourDesired back) override;
	void DrawTextClipped(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len, ColourDesired fore, ColourDesired back) override;
	void DrawTextTransparent(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len, ColourDesired fore) override;
	void MeasureWidths(Font &font_, const char *s, int len, XYPOSITION *positions) override;
	XYPOSITION WidthText(Font &font_, const char *s, int len) override;
	XYPOSITION Ascent(Font &font_) override;
	XYPOSITION Descent(Font &font_) override;
	XYPOSITION InternalLeading(Font &font_) override;
	XYPOSITION Height(Font &font_) override;
	XYPOSITION AverageCharWidth(Font &font_) override;

	void SetClip(PRectangle rc) override;
	void FlushCachedState() override;

	void SetUnicodeMode(bool unicodeMode_) override;
	void SetDBCSMode(int codePage) override;
};

}

// Font

Font::Font() noexcept : fid(nullptr) {
}

Font::~Font() {
}

void Font::Create(const FontParameters &fp) {
	Release();
	PangoFontDescription *description = pango_font_description_new();
	pango_font_description_set_family(description, fp.faceName ? fp.faceName : Platform::DefaultFont());
	pango_font_description_set_absolute_size(description, std::max(1.0f, std::round(fp.size)) * PANGO_SCALE);
	pango_font_description_set_weight(description, static_cast<PangoWeight>(fp.weight));
	pango_font_description_set_style(description, fp.italic ? PANGO_STYLE_ITALIC : PANGO_STYLE_NORMAL);
	fid = new FontMono(description);
	pango_font_description_free(description);
}

void Font::Release() {
	delete static_cast<FontMono *>(fid);
	fid = nullptr;
}

// Surface

void SurfaceMono::Init(WindowID wid) {
	// Only used to measure text
	InitPixMap(1, 1, nullptr, wid);
}

void SurfaceMono::Init(SurfaceID sid, WindowID) {
	Release();
	cr = cairo_reference(static_cast<cairo_t *>(sid));
	cairo_set_line_width(cr, 1.0);
}

void SurfaceMono::InitPixMap(int width, int height, Surface *surface_, WindowID) {
	Release();
	cairo_surface_t *image = cairo_image_surface_create(CAIRO_FORMAT_ARGB32, std::max(width, 1), std::max(height, 1));
	cr = cairo_create(image);
	cairo_surface_destroy(image);
	cairo_set_line_width(cr, 1.0);
	if (surface_)
		unicodeMode = static_cast<SurfaceMono *>(surface_)->unicodeMode;
}

void SurfaceMono::Release() {
	if (cr) {
		cairo_destroy(cr);
		cr = nullptr;
	}
}

bool SurfaceMono::Initialised() {
	return cr != nullptr;
}

void SurfaceMono::PenColour(ColourDesired fore) {
	pen = fore;
}

int SurfaceMono::LogPixelsY() {
	return logPixelsY;
}

int SurfaceMono::DeviceHeightFont(int points) {
	return (points * logPixelsY + 36) / 72;
}

void SurfaceMono::MoveTo(int x_, int y_) {
	x = x_;
	y = y_;
}

void SurfaceMono::LineTo(int x_, int y_) {
	// Scintilla expects lines to include their first pixel but not the last
	const int xDelta = x_ - x;
	const int yDelta = y_ - y;
	const int steps = std::max(std::abs(xDelta), std::abs(yDelta));
	if (steps > 0) {
		if (xDelta == 0) {
			cairo_rectangle(cr, x, yDelta > 0 ? y : y_ + 1, 1, steps);
		} else if (yDelta == 0) {
			cairo_rectangle(cr, xDelta > 0 ? x : x_ + 1, y, steps, 1);
		} else {
			for (int i = 0; i < steps; i++) {
				cairo_rectangle(cr, x + std::lround(static_cast<double>(xDelta) * i / steps),
					y + std::lround(static_cast<double>(yDelta) * i / steps), 1, 1);
			}
		}
		SetColour(pen);
		cairo_fill(cr);
	}
	x = x_;
	y = y_;
}

void SurfaceMono::Polygon(Point *pts, size_t npts, ColourDesired fore, ColourDesired back) {
	cairo_new_path(cr);
	for (size_t i = 0; i < npts; i++) {
		cairo_line_to(cr, std::floor(pts[i].x) + 0.5, std::floor(pts[i].y) + 0.5);
	}
	cairo_close_path(cr);
	FillAndStroke(fore, back);
}

void SurfaceMono::RectangleDraw(PRectangle rc, ColourDesired fore, ColourDesired back) {
	PathOutline(rc, 0.0);
	FillAndStroke(fore, back);
}

void SurfaceMono::FillRectangle(PRectangle rc, ColourDesired back) {
	PathRectangle(rc);
	SetColour(back);
	cairo_fill(cr);
}

void SurfaceMono::FillRectangle(PRectangle rc, Surface &surfacePattern) {
	cairo_t *crPattern = static_cast<SurfaceMono &>(surfacePattern).cr;
	cairo_pattern_t *pattern = cairo_pattern_create_for_surface(cairo_get_target(crPattern));
	cairo_pattern_set_extend(pattern, CAIRO_EXTEND_REPEAT);
	cairo_pattern_set_filter(pattern, CAIRO_FILTER_NEAREST);
	PathRectangle(rc);
	cairo_set_source(cr, pattern);
	cairo_fill(cr);
	cairo_pattern_destroy(pattern);
}

void SurfaceMono::RoundedRectangle(PRectangle rc, ColourDesired fore, ColourDesired back) {
	PathOutline(rc, 4.0);
	FillAndStroke(fore, back);
}

void SurfaceMono::AlphaRectangle(PRectangle rc, int cornerSize, ColourDesired fill, int alphaFill,
	ColourDesired outline, int alphaOutline, int) {
	if (rc.Width() < 1 || rc.Height() < 1)
		return;
	// The outline replaces the fill in the outermost pixels
	const PRectangle rcFill(rc.left + 1, rc.top + 1, rc.right - 1, rc.bottom - 1);
	if (!rcFill.Empty()) {
		if (cornerSize > 0) {
			PathOutline(PRectangle(rcFill.left - 0.5f, rcFill.top - 0.5f, rcFill.right + 0.5f, rcFill.bottom + 0.5f), cornerSize);
			cairo_save(cr);
			cairo_clip(cr);
		}
		PathRectangle(rcFill);
		SetColour(fill, alphaFill);
		cairo_fill(cr);
		if (cornerSize > 0)
			cairo_restore(cr);
	}
	PathOutline(rc, cornerSize);
	SetColour(outline, alphaOutline);
	cairo_stroke(cr);
}

void SurfaceMono::GradientRectangle(PRectangle rc, const std::vector<ColourStop> &stops, GradientOptions options) {
	cairo_pattern_t *pattern = options == GradientOptions::leftToRight ?
		cairo_pattern_create_linear(rc.left, rc.top, rc.right, rc.top) :
		cairo_pattern_create_linear(rc.left, rc.top, rc.left, rc.bottom);
	for (const ColourStop &stop : stops) {
		cairo_pattern_add_color_stop_rgba(pattern, stop.position, stop.colour.GetRedComponent(),
			stop.colour.GetGreenComponent(), stop.colour.GetBlueComponent(), stop.colour.GetAlphaComponent());
	}
	PathRectangle(rc);
	cairo_set_source(cr, pattern);
	cairo_fill(cr);
	cairo_pattern_destroy(pattern);
}

void SurfaceMono::DrawRGBAImage(PRectangle rc, int width, int height, const unsigned char *pixelsImage) {
	cairo_surface_t *image = cairo_image_surface_create(CAIRO_FORMAT_ARGB32, width, height);
	if (cairo_surface_status(image) == CAIRO_STATUS_SUCCESS) {
		cairo_surface_flush(image);
		unsigned char *data = cairo_image_surface_get_data(image);
		const int stride = cairo_image_surface_get_stride(image);
		for (int row = 0; row < height; row++) {
			RGBAImage::BGRAFromRGBA(data + row * stride, pixelsImage + row * width * RGBAImage::bytesPerPixel, width);
		}
		cairo_surface_mark_dirty(image);
		// Centred in the rectangle
		const double left = std::floor(rc.left + std::max(0.0f, (rc.Width() - width) / 2));
		const double top = std::floor(rc.top + std::max(0.0f, (rc.Height() - height) / 2));
		cairo_set_source_surface(cr, image, left, top);
		cairo_rectangle(cr, left, top, width, height);
		cairo_fill(cr);
	}
	cairo_surface_destroy(image);
}

void SurfaceMono::Ellipse(PRectangle rc, ColourDesired fore, ColourDesired back) {
	const double width = std::floor(rc.Width()) - 1.0;
	const double height = std::floor(rc.Height()) - 1.0;
	if (width <= 0.0 || height <= 0.0)
		return;
	cairo_new_path(cr);
	cairo_save(cr);
	cairo_translate(cr, std::floor(rc.left) + 0.5 + width / 2.0, std::floor(rc.top) + 0.5 + height / 2.0);
	cairo_scale(cr, width / 2.0, height / 2.0);
	cairo_arc(cr, 0.0, 0.0, 1.0, 0.0, 2.0 * pi);
	cairo_restore(cr);
	FillAndStroke(fore, back);
}

void SurfaceMono::Copy(PRectangle rc, Point from, Surface &surfaceSource) {
	cairo_t *crSource = static_cast<SurfaceMono &>(surfaceSource).cr;
	cairo_set_source_surface(cr, cairo_get_target(crSource),
		std::floor(rc.left) - std::floor(from.x), std::floor(rc.top) - std::floor(from.y));
	PathRectangle(rc);
	cairo_fill(cr);
}

void SurfaceMono::DrawTextAt(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len, ColourDesired fore) {
	std::string converted;
	std::string_view text(s, len);
	if (!unicodeMode) {
		converted = UTF8FromBytes(s, len);
		text = converted;
	}
	SetColour(fore);
	cairo_move_to(cr, std::round(rc.left), std::round(ybase));
	pango_cairo_show_layout_line(cr, pango_layout_get_line_readonly(FontFromFont(font_)->Layout(text), 0));
	cairo_new_path(cr);
}

void SurfaceMono::DrawTextNoClip(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len,
	ColourDesired fore, ColourDesired back) {
	FillRectangle(rc, back);
	DrawTextAt(rc, font_, ybase, s, len, fore);
}

void SurfaceMono::DrawTextClipped(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len,
	ColourDesired fore, ColourDesired back) {
	cairo_save(cr);
	SetClip(rc);
	DrawTextNoClip(rc, font_, ybase, s, len, fore, back);
	cairo_restore(cr);
}

void SurfaceMono::DrawTextTransparent(PRectangle rc, Font &font_, XYPOSITION ybase, const char *s, int len,
	ColourDesired fore) {
	DrawTextAt(rc, font_, ybase, s, len, fore);
}

void SurfaceMono::MeasureWidths(Font &font_, const char *s, int len, XYPOSITION *positions) {
	FontMono *font = FontFromFont(font_);
	if (!unicodeMode) {
		XYPOSITION position = 0;
		for (int i = 0; i < len; i++) {
			position += WidthFor(font, s + i, 1);
			positions[i] = position;
		}
		return;
	}

	// Byte offset and width of each cluster, put into the order of the text
	std::vector<std::pair<int, int>> clusters;
	PangoLayoutIter *iter = pango_layout_get_iter(font->Layout(std::string_view(s, len)));
	do {
		if (pango_layout_iter_get_run_readonly(iter)) {
			PangoRectangle logical {};
			pango_layout_iter_get_cluster_extents(iter, nullptr, &logical);
			clusters.emplace_back(pango_layout_iter_get_index(iter), logical.width);
		}
	} while (pango_layout_iter_next_cluster(iter));
	pango_layout_iter_free(iter);
	std::sort(clusters.begin(), clusters.end());

	XYACCUMULATOR position = 0;
	int i = 0;
	for (size_t c = 0; c < clusters.size(); c++) {
		const int end = std::min(len, c + 1 < clusters.size() ? clusters[c + 1].first : len);
		int characters = 0;
		for (int j = i; j < end; j++) {
			if (!UTF8IsTrailByte(static_cast<unsigned char>(s[j])))
				characters++;
		}
		const XYACCUMULATOR width = static_cast<XYACCUMULATOR>(clusters[c].second) / PANGO_SCALE;
		// A ligature is split evenly, so that the caret can be placed inside of it
		int character = 0;
		for (; i < end; i++) {
			if (!UTF8IsTrailByte(static_cast<unsigned char>(s[i])))
				character++;
			positions[i] = static_cast<XYPOSITION>(position + width * character / std::max(characters, 1));
		}
		position += width;
	}
	for (; i < len; i++) {
		positions[i] = static_cast<XYPOSITION>(position);
	}
}

XYPOSITION SurfaceMono::WidthText(Font &font_, const char *s, int len) {
	return WidthFor(FontFromFont(font_), s, len);
}

XYPOSITION SurfaceMono::Ascent(Font &font_) {
	return FontFromFont(font_)->ascent;
}

XYPOSITION SurfaceMono::Descent(Font &font_) {
	return FontFromFont(font_)->descent;
}

XYPOSITION SurfaceMono::InternalLeading(Font &font_) {
	const FontMono *font = FontFromFont(font_);
	return std::max(0.0f, font->ascent + font->descent - font->size);
}

XYPOSITION SurfaceMono::Height(Font &font_) {
	const FontMono *font = FontFromFont(font_);
	return font->ascent + font->descent;
}

XYPOSITION SurfaceMono::AverageCharWidth(Font &font_) {
	return FontFromFont(font_)->AverageWidth();
}

void SurfaceMono::SetClip(PRectangle rc) {
	PathRectangle(rc);
	cairo_clip(cr);
}

void SurfaceMono::FlushCachedState() {
}

void SurfaceMono::SetUnicodeMode(bool unicodeMode_) {
	unicodeMode = unicodeMode_;
}

void SurfaceMono::SetDBCSMode(int) {
}

Surface *Surface::Allocate(int) {
	return new SurfaceMono();
}

// Window

Window::~Window() {
}

void Window::Destroy() {
	if (wid) {
		Show(false);
		wid = nullptr;
	}
}

PRectangle Window::GetPosition() const {
	return wid ? WindowFromID(wid)->position : PRectangle();
}

void Window::SetPosition(PRectangle rc) {
	if (wid) {
		MonoWindow *window = WindowFromID(wid);
		window->position = rc;
		if (window->visible)
			Show();
	}
}

void Window::SetPositionRelative(PRectangle rc, const Window *relativeTo) {
	// Popup positions are always relative to the control, only keep them on screen
	MonoWindow main(WindowFromID(relativeTo->GetID())->callbacks, windowMain);
	Window screen;
	screen = static_cast<WindowID>(&main);
	const PRectangle rcScreen = screen.GetMonitorRect(Point(rc.left, rc.top));
	if (!rcScreen.Empty()) {
		if (rc.right > rcScreen.right)
			rc.Move(rcScreen.right - rc.right, 0);
		if (rc.bottom > rcScreen.bottom)
			rc.Move(0, rcScreen.bottom - rc.bottom);
		if (rc.left < rcScreen.left)
			rc.Move(rcScreen.left - rc.left, 0);
		if (rc.top < rcScreen.top)
			rc.Move(0, rcScreen.top - rc.top);
	}
	SetPosition(rc);
}

PRectangle Window::GetClientPosition() const {
	const PRectangle rc = GetPosition();
	return PRectangle(0, 0, rc.Width(), rc.Height());
}

void Window::Show(bool show) {
	MonoWindow *window = WindowFromID(wid);
	if (!window || window->kind == windowMain)
		return;
	if (show) {
		window->visible = true;
		window->callbacks->popupShow(window->kind,
			static_cast<int>(window->position.left), static_cast<int>(window->position.top),
			static_cast<int>(window->position.right), static_cast<int>(window->position.bottom));
	} else if (window->visible) {
		window->visible = false;
		window->callbacks->popupHide(window->kind);
	}
}

void Window::InvalidateAll() {
	InvalidateRectangle(GetClientPosition());
}

void Window::InvalidateRectangle(PRectangle rc) {
	const MonoWindow *window = WindowFromID(wid);
	if (!window)
		return;
	if (window->kind == windowMain) {
		window->callbacks->invalidate(static_cast<int>(std::floor(rc.left)), static_cast<int>(std::floor(rc.top)),
			static_cast<int>(std::ceil(rc.right)), static_cast<int>(std::ceil(rc.bottom)));
	} else if (window->visible) {
		window->callbacks->popupInvalidate(window->kind);
	}
}

void Window::SetFont(Font &) {
}

void Window::SetCursor(Cursor curs) {
	const MonoWindow *window = WindowFromID(wid);
	if (window && window->kind == windowMain && curs != cursorLast) {
		cursorLast = curs;
		window->callbacks->setCursor(curs);
	}
}

PRectangle Window::GetMonitorRect(Point pt) {
	int rect[4] = {};
	if (wid)
		WindowFromID(wid)->callbacks->monitorRect(static_cast<int>(pt.x), static_cast<int>(pt.y), rect);
	return PRectangle::FromInts(rect[0], rect[1], rect[2], rect[3]);
}

// ListBox

ListBox::ListBox() noexcept {
}

ListBox::~ListBox() {
}

namespace {

constexpr int listBorder = 1;
constexpr int listTextInset = 2;
constexpr int listImageInset = 1;
constexpr int listScrollWidth = 14;
constexpr int listMinThumb = 16;

constexpr ColourDesired listFore(0, 0, 0);
constexpr ColourDesired listBack(0xff, 0xff, 0xff);
constexpr ColourDesired listSelectedFore(0xff, 0xff, 0xff);
constexpr ColourDesired listSelectedBack(0, 0x78, 0xd7);
constexpr ColourDesired listFrame(0x80, 0x80, 0x80);
constexpr ColourDesired listScrollBack(0xf0, 0xf0, 0xf0);
constexpr ColourDesired listScrollThumb(0xb0, 0xb0, 0xb0);

class ListBoxImpl : public ListBoxMono {
	struct Item {
		std::string text;
		int image;
	};

	std::unique_ptr<MonoWindow> window;
	std::vector<Item> items;
	RGBAImageSet images;
	Font fontCopy;
	IListBoxDelegate *delegate = nullptr;
	bool unicodeMode = true;
	int visibleRows = 5;
	int averageCharWidth = 8;
	int rowHeight = 16;
	int topRow = 0;
	int selection = -1;
	bool draggingThumb = false;
	XYPOSITION dragOffset = 0;

	int TextOffset() const {
		const int imageWidth = images.GetWidth();
		return listBorder + listTextInset + (imageWidth ? imageWidth + listImageInset * 2 : 0);
	}
	int RowsShown() const {
		return std::max(1, static_cast<int>(GetClientPosition().Height() - listBorder * 2) / rowHeight);
	}
	int MaxTopRow() const {
		return std::max(0, static_cast<int>(items.size()) - RowsShown());
	}
	bool HasScrollBar() const {
		return MaxTopRow() > 0;
	}
	PRectangle ScrollRectangle() const {
		const PRectangle rc = GetClientPosition();
		return PRectangle(rc.right - listBorder - listScrollWidth, listBorder, rc.right - listBorder, rc.bottom - listBorder);
	}
	PRectangle ThumbRectangle() const {
		PRectangle rc = ScrollRectangle();
		const XYPOSITION height = std::max<XYPOSITION>(listMinThumb, rc.Height() * RowsShown() / items.size());
		rc.top += (rc.Height() - height) * topRow / MaxTopRow();
		rc.bottom = rc.top + height;
		return PRectangle(rc.left + 2, rc.top, rc.right - 2, rc.bottom);
	}
	void SetTopRow(int row) {
		row = std::max(0, std::min(row, MaxTopRow()));
		if (row != topRow) {
			topRow = row;
			InvalidateAll();
		}
	}
	void SetSelection(int n) {
		if (n >= static_cast<int>(items.size()))
			n = -1;
		selection = n;
		InvalidateAll();
		if (delegate) {
			ListBoxEvent event(ListBoxEvent::EventType::selectionChange);
			delegate->ListNotify(&event);
		}
	}

public:
	~ListBoxImpl() override {
		fontCopy.Release();
	}

	void SetFont(Font &font) override {
		fontCopy.Release();
		fontCopy.SetID(new FontMono(FontFromFont(font)->Description()));
		rowHeight = static_cast<int>(FontFromFont(font)->ascent + FontFromFont(font)->descent) + 2;
		rowHeight = std::max(rowHeight, images.GetHeight());
	}
	void Create(Window &parent, int, Point, int, bool unicodeMode_, int) override {
		window = std::make_unique<MonoWindow>(WindowFromID(parent.GetID())->callbacks, windowList);
		wid = window.get();
		unicodeMode = unicodeMode_;
	}
	void SetAverageCharWidth(int width) override {
		averageCharWidth = width;
	}
	void SetVisibleRows(int rows) override {
		visibleRows = rows;
	}
	int GetVisibleRows() const override {
		return visibleRows;
	}
	PRectangle GetDesiredRect() override {
		PRectangle rc = GetPosition();
		int rows = static_cast<int>(items.size());
		if (rows == 0 || rows > visibleRows)
			rows = visibleRows;
		rc.bottom = rc.top + rows * rowHeight + listBorder * 2;

		// Measuring every item is slow for long lists, so only do that for the longest ones
		size_t longest = 0;
		for (const Item &item : items)
			longest = std::max(longest, item.text.length());
		int width = averageCharWidth * 12;
		int measured = 0;
		std::unique_ptr<Surface> surface(Surface::Allocate(0));
		surface->Init(wid);
		surface->SetUnicodeMode(unicodeMode);
		for (const Item &item : items) {
			if (item.text.length() + 3 >= longest && measured < 50) {
				width = std::max(width, static_cast<int>(std::ceil(
					surface->WidthText(fontCopy, item.text.c_str(), static_cast<int>(item.text.length())))));
				measured++;
			}
		}
		rc.right = rc.left + TextOffset() + width + averageCharWidth + listBorder;
		if (static_cast<int>(items.size()) > rows)
			rc.right += listScrollWidth;
		return rc;
	}
	int CaretFromEdge() override {
		return TextOffset();
	}
	void Clear() override {
		items.clear();
		topRow = 0;
		selection = -1;
		draggingThumb = false;
	}
	void Append(char *s, int type) override {
		items.push_back({s, type});
	}
	int Length() override {
		return static_cast<int>(items.size());
	}
	void Select(int n) override {
		if (n >= 0)
			SetTopRow(n - RowsShown() / 2);
		SetSelection(n);
	}
	int GetSelection() override {
		return selection;
	}
	int Find(const char *) override {
		return -1;
	}
	void GetValue(int n, char *value, int len) override {
		std::snprintf(value, len, "%s", n >= 0 && n < static_cast<int>(items.size()) ? items[n].text.c_str() : "");
	}
	void RegisterImage(int type, const char *xpm_data) override {
		const XPM xpm(xpm_data);
		images.Add(type, new RGBAImage(xpm));
	}
	void RegisterRGBAImage(int type, int width, int height, const unsigned char *pixelsImage) override {
		images.Add(type, new RGBAImage(width, height, 1.0, pixelsImage));
	}
	void ClearRegisteredImages() override {
		images.Clear();
	}
	void SetDelegate(IListBoxDelegate *lbDelegate) override {
		delegate = lbDelegate;
	}
	void SetList(const char *list, char separator, char typesep) override {
		Clear();
		const std::string_view all(list);
		size_t start = 0;
		while (start <= all.length()) {
			const size_t end = std::min(all.find(separator, start), all.length());
			std::string text(all.substr(start, end - start));
			int image = -1;
			const size_t type = text.rfind(typesep);
			if (type != std::string::npos) {
				image = std::atoi(text.c_str() + type + 1);
				text.resize(type);
			}
			items.push_back({std::move(text), image});
			start = end + 1;
		}
	}

	void Paint(Surface *surface) override {
		const PRectangle rc = GetClientPosition();
		surface->SetUnicodeMode(unicodeMode);
		surface->RectangleDraw(rc, listFrame, listBack);
		if (!fontCopy.GetID())
			return;
		surface->SetClip(PRectangle(listBorder, listBorder, rc.right - listBorder, rc.bottom - listBorder));

		const XYPOSITION rowRight = rc.right - listBorder - (HasScrollBar() ? listScrollWidth : 0);
		for (int row = 0; row <= RowsShown(); row++) {
			const int n = topRow + row;
			if (n >= static_cast<int>(items.size()))
				break;
			const Item &item = items[n];
			const XYPOSITION top = static_cast<XYPOSITION>(listBorder + row * rowHeight);
			const PRectangle rcText(TextOffset() - listTextInset, top, rowRight, top + rowHeight);
			if (n == selection)
				surface->FillRectangle(rcText, listSelectedBack);
			if (const RGBAImage *image = images.Get(item.image)) {
				const XYPOSITION left = listBorder + listImageInset;
				surface->DrawRGBAImage(PRectangle(left, top, left + images.GetWidth(), top + rowHeight),
					image->GetWidth(), image->GetHeight(), image->Pixels());
			}
			PRectangle rcItem = rcText;
			rcItem.left += listTextInset;
			surface->DrawTextTransparent(rcItem, fontCopy, top + 1 + surface->Ascent(fontCopy),
				item.text.c_str(), static_cast<int>(item.text.length()),
				n == selection ? listSelectedFore : listFore);
		}

		if (HasScrollBar()) {
			surface->FillRectangle(ScrollRectangle(), listScrollBack);
			surface->FillRectangle(ThumbRectangle(), listScrollThumb);
		}
	}

	void Mouse(MouseEvent event, Point pt) override {
		if (event == MouseEvent::up) {
			draggingThumb = false;
		} else if (event == MouseEvent::move) {
			if (draggingThumb) {
				const PRectangle rcScroll = ScrollRectangle();
				const XYPOSITION range = rcScroll.Height() - ThumbRectangle().Height();
				if (range > 0)
					SetTopRow(static_cast<int>(std::lround((pt.y - dragOffset - rcScroll.top) * MaxTopRow() / range)));
			}
		} else if (HasScrollBar() && pt.x >= ScrollRectangle().left) {
			const PRectangle rcThumb = ThumbRectangle();
			if (pt.y < rcThumb.top) {
				SetTopRow(topRow - RowsShown());
			} else if (pt.y >= rcThumb.bottom) {
				SetTopRow(topRow + RowsShown());
			} else {
				draggingThumb = true;
				dragOffset = pt.y - rcThumb.top;
			}
		} else {
			const int n = topRow + static_cast<int>(pt.y - listBorder) / rowHeight;
			if (n < 0 || n >= static_cast<int>(items.size()))
				return;
			if (n != selection)
				SetSelection(n);
			if (event == MouseEvent::doubleClick && delegate) {
				ListBoxEvent doubleClick(ListBoxEvent::EventType::doubleClick);
				delegate->ListNotify(&doubleClick);
			}
		}
	}

	void ScrollRows(int rows) override {
		SetTopRow(topRow + rows);
	}
};

}

ListBox *ListBox::Allocate() {
	return new ListBoxImpl();
}

// Menu: the Editor always shows its own context menu, so there is no built-in one

Menu::Menu() noexcept : mid(nullptr) {
}

void Menu::CreatePopUp() {
}

void Menu::Destroy() {
}

void Menu::Show(Point, Window &) {
}

// DynamicLibrary

namespace {

class DynamicLibraryMono : public DynamicLibrary {
	void *module;
public:
	explicit DynamicLibraryMono(const char *modulePath) noexcept : module(dlopen(modulePath, RTLD_LAZY)) {
	}
	~DynamicLibraryMono() override {
		if (module)
			dlclose(module);
	}
	Function FindFunction(const char *name) override {
		return module ? dlsym(module, name) : nullptr;
	}
	bool IsValid() override {
		return module != nullptr;
	}
};

}

DynamicLibrary *DynamicLibrary::Load(const char *modulePath) {
	return new DynamicLibraryMono(modulePath);
}

// Platform

void Scintilla::SetLogPixelsY(int dpi) noexcept {
	logPixelsY = dpi;
}

ColourDesired Platform::Chrome() {
	return ColourDesired(0xf0, 0xf0, 0xf0);
}

ColourDesired Platform::ChromeHighlight() {
	return ColourDesired(0xff, 0xff, 0xff);
}

const char *Platform::DefaultFont() {
	return "Verdana";
}

int Platform::DefaultFontSize() {
	return 8;
}

unsigned int Platform::DoubleClickTime() {
	return 500;
}

void Platform::DebugDisplay(const char *s) {
	std::fputs(s, stderr);
}

void Platform::DebugPrintf(const char *format, ...) {
	va_list args;
	va_start(args, format);
	std::vfprintf(stderr, format, args);
	va_end(args);
}

bool Platform::ShowAssertionPopUps(bool) {
	return false;
}

void Platform::Assert(const char *c, const char *file, int line) {
	std::fprintf(stderr, "Assertion [%s] failed at %s %d\n", c, file, line);
	std::abort();
}
