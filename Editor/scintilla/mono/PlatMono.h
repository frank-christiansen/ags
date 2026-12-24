// Scintilla platform layer for the AGS Editor running under Mono
/** @file PlatMono.h
 ** Declarations shared by the platform layer and the control implementation.
 ** All the actual windows are managed controls, this side only draws into
 ** pixel buffers and tells the managed side what to do through callbacks.
 **/

#ifndef PLATMONO_H
#define PLATMONO_H

namespace Scintilla {

/// Callbacks into the managed control.
/// Must match ScintillaNET.Scintilla.MonoCallbacks (Scintilla.Mono.cs).
/// All coordinates are relative to the client area of the control.
struct MonoCallbacks {
	void (*notify)(SCNotification *scn);
	void (*invalidate)(int left, int top, int right, int bottom);
	void (*scrollInfo)(int vertPos, int vertMax, int vertPage, int horzPos, int horzMax, int horzPage);
	void (*setCursor)(int cursor);
	/// Starts or restarts a repeating timer; stops it if millis is 0
	void (*setTimer)(int timer, int millis);
	void (*popupShow)(int window, int left, int top, int right, int bottom);
	void (*popupHide)(int window);
	void (*popupInvalidate)(int window);
	/// Writes left, top, right, bottom of the screen that the point is on
	void (*monitorRect)(int x, int y, int *rect);
	/// Text is UTF-8, shape is one of MonoTextShape
	void (*copy)(const char *text, int length, int shape);
	void (*paste)();
	void (*grabFocus)();
};

enum MonoTextShape { shapeStream = 0, shapeRectangular = 1, shapeLine = 2 };

enum MonoWindowKind { windowMain = 0, windowCallTip = 1, windowList = 2 };

/// What a WindowID points to.
struct MonoWindow {
	const MonoCallbacks *callbacks;
	MonoWindowKind kind;
	PRectangle position;
	bool visible = false;

	MonoWindow(const MonoCallbacks *callbacks_, MonoWindowKind kind_) noexcept :
		callbacks(callbacks_), kind(kind_) {
	}
};

/// A list box which draws itself and handles its own mouse input.
class ListBoxMono : public ListBox {
public:
	enum class MouseEvent { down, move, up, doubleClick };
	virtual void Paint(Surface *surface) = 0;
	virtual void Mouse(MouseEvent event, Point pt) = 0;
	virtual void ScrollRows(int rows) = 0;
};

void SetLogPixelsY(int dpi) noexcept;

}

#endif
