// Scintilla platform layer for the AGS Editor running under Mono
/** @file ScintillaMono.cxx
 ** Subclass of ScintillaBase which is hosted by a managed control, and the
 ** C functions that the managed control uses to talk to it.
 **/

#include <cstddef>
#include <cstdlib>
#include <cassert>
#include <cstring>
#include <cmath>

#include <new>
#include <stdexcept>
#include <string>
#include <vector>
#include <map>
#include <set>
#include <forward_list>
#include <algorithm>
#include <memory>
#include <chrono>

#include <cairo.h>

#include "Platform.h"

#include "ILoader.h"
#include "ILexer.h"
#include "Scintilla.h"

#include "CharacterCategory.h"
#include "Position.h"
#include "UniqueString.h"
#include "SplitVector.h"
#include "Partitioning.h"
#include "RunStyles.h"
#include "ContractionState.h"
#include "CellBuffer.h"
#include "CallTip.h"
#include "KeyMap.h"
#include "Indicator.h"
#include "LineMarker.h"
#include "Style.h"
#include "ViewStyle.h"
#include "CharClassify.h"
#include "Decoration.h"
#include "CaseFolder.h"
#include "Document.h"
#include "CaseConvert.h"
#include "Selection.h"
#include "PositionCache.h"
#include "EditModel.h"
#include "MarginView.h"
#include "EditView.h"
#include "Editor.h"
#include "AutoComplete.h"
#include "ScintillaBase.h"

#include "PlatMono.h"

using namespace Scintilla;

namespace {

constexpr int wheelNotch = 120;
constexpr int idleMillis = 1;
constexpr int caretBlinkMillis = 530;

unsigned int CurrentTime() noexcept {
	return static_cast<unsigned int>(std::chrono::duration_cast<std::chrono::milliseconds>(
		std::chrono::steady_clock::now().time_since_epoch()).count());
}

}

class ScintillaMono : public ScintillaBase {
	const MonoCallbacks callbacks;
	MonoWindow mainWindow;
	MonoWindow callTipWindow;

	enum { idleTimer = tickDwell + 1 };
	bool timersRunning[tickDwell + 1] {};
	bool idleWorkQueued = false;
	bool idleTimerRunning = false;

	bool capturedMouse = false;
	int wheelDelta = 0;

	// Last values reported to the managed scroll bars
	Sci::Line vertMax = -1;
	Sci::Line vertPage = -1;
	int horzMax = -1;
	int horzPage = -1;

	void Initialise() override;
	void ReportScrollInfo();
	void UpdateIdleTimer();
	bool PaintOnto(cairo_t *cr, PRectangle rcArea);

	void SetVerticalScrollPos() override;
	void SetHorizontalScrollPos() override;
	bool ModifyScrollBars(Sci::Line nMax, Sci::Line nPage) override;
	void Copy() override;
	void CopyToClipboard(const SelectionText &selectedText) override;
	void Paste() override;
	void ClaimSelection() override;
	void NotifyChange() override;
	void NotifyParent(SCNotification scn) override;
	CaseFolder *CaseFolderForEncoding() override;
	std::string CaseMapString(const std::string &s, int caseMapping) override;
	void StartDrag() override;
	void SetMouseCapture(bool on) override;
	bool HaveMouseCapture() override;
	bool SetIdle(bool on) override;
	void QueueIdleWork(WorkNeeded::workItems items, Sci::Position upTo) override;
	bool FineTickerRunning(TickReason reason) override;
	void FineTickerStart(TickReason reason, int millis, int tolerance) override;
	void FineTickerCancel(TickReason reason) override;
	void CreateCallTipWindow(PRectangle rc) override;
	void AddToPopUp(const char *label, int cmd, bool enabled) override;
	sptr_t DefWndProc(unsigned int iMessage, uptr_t wParam, sptr_t lParam) override;

	ListBoxMono *List() const noexcept {
		return static_cast<ListBoxMono *>(ac.lb.get());
	}

public:
	explicit ScintillaMono(const MonoCallbacks &callbacks_);
	~ScintillaMono() override;

	sptr_t WndProc(unsigned int iMessage, uptr_t wParam, sptr_t lParam) override;

	void Resize(int width, int height);
	bool PaintArea(unsigned char *pixels, int stride, int left, int top, int right, int bottom);
	void PaintPopup(int window, unsigned char *pixels, int stride, int width, int height);
	void Tick(int timer);
	void ScrollFromBar(bool vertical, int position);
	bool Key(int key, int modifiers);
	void Text(const char *text, int length);
	void MouseDown(bool rightButton, Point pt, int modifiers);
	void MouseMove(Point pt, int modifiers);
	void MouseUp(Point pt, int modifiers);
	void MouseOut();
	void MouseWheel(int delta, int lines, int modifiers);
	void Focus(bool focused);
	void PopupMouse(int window, ListBoxMono::MouseEvent event, Point pt);
	void PasteText(const char *text, int length, int shape);
};

ScintillaMono::ScintillaMono(const MonoCallbacks &callbacks_) :
	callbacks(callbacks_), mainWindow(&callbacks, windowMain), callTipWindow(&callbacks, windowCallTip) {
	wMain = &mainWindow;
	Initialise();
}

ScintillaMono::~ScintillaMono() {
	// Must be done while the callbacks are still there
	CancelModes();
	Finalise();
	ct.wCallTip = nullptr;
}

void ScintillaMono::Initialise() {
	caret.period = caretBlinkMillis;
}

// Scrolling

void ScintillaMono::ReportScrollInfo() {
	callbacks.scrollInfo(static_cast<int>(topLine), static_cast<int>(vertMax), static_cast<int>(vertPage),
		xOffset, horzMax, horzPage);
}

void ScintillaMono::SetVerticalScrollPos() {
	DwellEnd(true);
	ReportScrollInfo();
}

void ScintillaMono::SetHorizontalScrollPos() {
	DwellEnd(true);
	ReportScrollInfo();
}

bool ScintillaMono::ModifyScrollBars(Sci::Line nMax, Sci::Line nPage) {
	// A page larger than the range hides the scroll bar
	if (!verticalScrollBarVisible)
		nPage = nMax + 1;
	const int horzMaxNew = std::max(scrollWidth, 0);
	int horzPageNew = static_cast<int>(GetTextRectangle().Width());
	if (!horizontalScrollBarVisible || Wrapping())
		horzPageNew = horzMaxNew + 1;
	if (nMax == vertMax && nPage == vertPage && horzMaxNew == horzMax && horzPageNew == horzPage)
		return false;
	vertMax = nMax;
	vertPage = nPage;
	horzMax = horzMaxNew;
	horzPage = horzPageNew;
	ReportScrollInfo();
	if (scrollWidth < horzPageNew && xOffset != 0)
		HorizontalScrollTo(0);
	return true;
}

void ScintillaMono::ScrollFromBar(bool vertical, int position) {
	if (vertical)
		ScrollTo(position, false);
	else
		HorizontalScrollTo(position);
}

// Clipboard

void ScintillaMono::Copy() {
	if (!sel.Empty()) {
		SelectionText selectedText;
		CopySelectionRange(&selectedText);
		CopyToClipboard(selectedText);
	}
}

void ScintillaMono::CopyToClipboard(const SelectionText &selectedText) {
	callbacks.copy(selectedText.Data(), static_cast<int>(selectedText.Length()),
		selectedText.rectangular ? shapeRectangular : (selectedText.lineCopy ? shapeLine : shapeStream));
}

// CanPaste does not check the clipboard: the Editor asks for it after each key press,
// and on X11 that would have to wait for the program which owns the clipboard.

void ScintillaMono::Paste() {
	// The managed side answers with PasteText
	callbacks.paste();
}

void ScintillaMono::PasteText(const char *text, int length, int shape) {
	UndoGroup ug(pdoc);
	const bool isLine = SelectionEmpty() && shape == shapeLine;
	ClearSelection(multiPasteMode == SC_MULTIPASTE_EACH);
	InsertPasteShape(text, length,
		shape == shapeRectangular ? pasteRectangular : (isLine ? pasteLine : pasteStream));
	Redraw();
}

void ScintillaMono::ClaimSelection() {
	// The primary selection is not available through Windows Forms
}

// Notifications

void ScintillaMono::NotifyChange() {
}

void ScintillaMono::NotifyParent(SCNotification scn) {
	scn.nmhdr.hwndFrom = nullptr;
	scn.nmhdr.idFrom = GetCtrlID();
	callbacks.notify(&scn);
}

// Text conversion

CaseFolder *ScintillaMono::CaseFolderForEncoding() {
	if (IsUnicodeMode())
		return new CaseFolderUnicode();
	return Editor::CaseFolderForEncoding();
}

std::string ScintillaMono::CaseMapString(const std::string &s, int caseMapping) {
	if (s.empty() || caseMapping == cmSame || !IsUnicodeMode())
		return Editor::CaseMapString(s, caseMapping);
	return CaseConvertString(s, caseMapping == cmUpper ? CaseConversionUpper : CaseConversionLower);
}

// Mouse capture and dragging

void ScintillaMono::StartDrag() {
	// Text can only be dragged within the control
	inDragDrop = ddDragging;
	SetMouseCapture(true);
	DisplayCursor(Window::cursorArrow);
}

void ScintillaMono::SetMouseCapture(bool on) {
	// Windows Forms captures the mouse by itself while a button is held
	capturedMouse = on && mouseDownCaptures;
}

bool ScintillaMono::HaveMouseCapture() {
	return capturedMouse;
}

// Timers

void ScintillaMono::UpdateIdleTimer() {
	const bool wanted = idler.state || idleWorkQueued;
	if (wanted != idleTimerRunning) {
		idleTimerRunning = wanted;
		callbacks.setTimer(idleTimer, wanted ? idleMillis : 0);
	}
}

bool ScintillaMono::SetIdle(bool on) {
	idler.state = on;
	UpdateIdleTimer();
	return true;
}

void ScintillaMono::QueueIdleWork(WorkNeeded::workItems items, Sci::Position upTo) {
	Editor::QueueIdleWork(items, upTo);
	idleWorkQueued = true;
	UpdateIdleTimer();
}

bool ScintillaMono::FineTickerRunning(TickReason reason) {
	return timersRunning[reason];
}

void ScintillaMono::FineTickerStart(TickReason reason, int millis, int) {
	timersRunning[reason] = true;
	callbacks.setTimer(reason, millis);
}

void ScintillaMono::FineTickerCancel(TickReason reason) {
	if (timersRunning[reason]) {
		timersRunning[reason] = false;
		callbacks.setTimer(reason, 0);
	}
}

void ScintillaMono::Tick(int timer) {
	if (timer < idleTimer) {
		if (timersRunning[timer])
			TickFor(static_cast<TickReason>(timer));
		return;
	}
	if (idleWorkQueued) {
		idleWorkQueued = false;
		IdleWork();
	}
	if (idler.state && !Idle())
		idler.state = false;
	UpdateIdleTimer();
}

// Popups

void ScintillaMono::CreateCallTipWindow(PRectangle) {
	if (!ct.wCallTip.Created()) {
		ct.wCallTip = &callTipWindow;
		ct.wDraw = &callTipWindow;
	}
}

void ScintillaMono::AddToPopUp(const char *, int, bool) {
}

void ScintillaMono::PopupMouse(int window, ListBoxMono::MouseEvent event, Point pt) {
	if (window == windowCallTip) {
		if (event == ListBoxMono::MouseEvent::down) {
			ct.MouseClick(pt);
			CallTipClick();
		}
	} else if (ac.Active()) {
		List()->Mouse(event, pt);
	}
}

void ScintillaMono::PaintPopup(int window, unsigned char *pixels, int stride, int width, int height) {
	cairo_surface_t *image = cairo_image_surface_create_for_data(pixels, CAIRO_FORMAT_ARGB32, width, height, stride);
	cairo_t *cr = cairo_create(image);
	std::unique_ptr<Surface> surface(Surface::Allocate(technology));
	surface->Init(cr, wMain.GetID());
	surface->SetUnicodeMode(IsUnicodeMode());
	surface->SetDBCSMode(CodePage());
	if (window == windowCallTip) {
		// The outermost pixels are covered by the border
		surface->FillRectangle(PRectangle::FromInts(0, 0, width, height), Platform::Chrome());
		if (ct.wCallTip.Created())
			ct.PaintCT(surface.get());
	} else if (ac.Active()) {
		List()->Paint(surface.get());
	}
	surface->Release();
	cairo_destroy(cr);
	cairo_surface_destroy(image);
}

// Window

void ScintillaMono::Resize(int width, int height) {
	mainWindow.position = PRectangle::FromInts(0, 0, width, height);
	ChangeSize();
}

bool ScintillaMono::PaintArea(unsigned char *pixels, int stride, int left, int top, int right, int bottom) {
	cairo_surface_t *image = cairo_image_surface_create_for_data(pixels, CAIRO_FORMAT_ARGB32,
		right - left, bottom - top, stride);
	cairo_surface_set_device_offset(image, -left, -top);
	cairo_t *cr = cairo_create(image);

	paintState = painting;
	rcPaint = PRectangle::FromInts(left, top, right, bottom);
	paintingAllText = rcPaint.Contains(GetClientRectangle());
	{
		std::unique_ptr<Surface> surface(Surface::Allocate(technology));
		surface->Init(cr, wMain.GetID());
		surface->SetUnicodeMode(IsUnicodeMode());
		surface->SetDBCSMode(CodePage());
		Paint(surface.get(), rcPaint);
		surface->Release();
	}
	const bool completed = paintState != paintAbandoned;
	paintState = notPainting;

	cairo_destroy(cr);
	cairo_surface_destroy(image);
	return completed;
}

// Input

bool ScintillaMono::Key(int key, int modifiers) {
	bool consumed = false;
	KeyDownWithModifiers(key, modifiers, &consumed);
	return consumed;
}

void ScintillaMono::Text(const char *text, int length) {
	InsertCharacter(text, length, CharacterSource::directInput);
}

void ScintillaMono::MouseDown(bool rightButton, Point pt, int modifiers) {
	if (rightButton) {
		if (!PointInSelection(pt)) {
			CancelModes();
			SetEmptySelection(PositionFromLocation(pt));
		}
		RightButtonDownWithModifiers(pt, CurrentTime(), modifiers);
	} else {
		ButtonDownWithModifiers(pt, CurrentTime(), modifiers);
	}
}

void ScintillaMono::MouseMove(Point pt, int modifiers) {
	if (ptMouseLast != pt)
		ButtonMoveWithModifiers(pt, CurrentTime(), modifiers);
}

void ScintillaMono::MouseUp(Point pt, int modifiers) {
	// Dropping dragged text deletes and inserts it
	UndoGroup ug(pdoc, inDragDrop == ddDragging);
	ButtonUpWithModifiers(pt, CurrentTime(), modifiers);
	SetDragPosition(SelectionPosition(Sci::invalidPosition));
}

void ScintillaMono::MouseOut() {
	MouseLeave();
}

void ScintillaMono::MouseWheel(int delta, int lines, int modifiers) {
	wheelDelta -= delta;
	const int notches = wheelDelta / wheelNotch;
	if (notches == 0)
		return;
	wheelDelta -= notches * wheelNotch;
	if (ac.Active()) {
		List()->ScrollRows(notches * lines);
	} else if (modifiers & SCMOD_CTRL) {
		KeyCommand(notches > 0 ? SCI_ZOOMOUT : SCI_ZOOMIN);
	} else {
		ScrollTo(topLine + static_cast<Sci::Line>(notches) * lines);
	}
}

void ScintillaMono::Focus(bool focused) {
	SetFocusState(focused);
}

// Messages

sptr_t ScintillaMono::DefWndProc(unsigned int, uptr_t, sptr_t) {
	return 0;
}

sptr_t ScintillaMono::WndProc(unsigned int iMessage, uptr_t wParam, sptr_t lParam) {
	try {
		if (iMessage == SCI_GRABFOCUS) {
			callbacks.grabFocus();
			return 0;
		}
		return ScintillaBase::WndProc(iMessage, wParam, lParam);
	} catch (std::bad_alloc &) {
		errorStatus = SC_STATUS_BADALLOC;
	} catch (...) {
		errorStatus = SC_STATUS_FAILURE;
	}
	return 0;
}

// Functions called by ScintillaNET, see Scintilla.Mono.cs

#define AGS_SCI_API extern "C" __attribute__((visibility("default")))

AGS_SCI_API ScintillaMono *AgsSci_Create(const MonoCallbacks *callbacks, int dpi) {
	SetLogPixelsY(dpi);
	return new ScintillaMono(*callbacks);
}

AGS_SCI_API void AgsSci_Destroy(ScintillaMono *sci) {
	delete sci;
}

AGS_SCI_API sptr_t AgsSci_DirectFunction(ScintillaMono *sci, unsigned int message, uptr_t wParam, sptr_t lParam) {
	return sci->WndProc(message, wParam, lParam);
}

AGS_SCI_API void AgsSci_Resize(ScintillaMono *sci, int width, int height) {
	sci->Resize(width, height);
}

/// Paints an area of the control into 32-bit BGRA pixels, which begin with the top left pixel of that area.
/// Returns 0 if the whole control has to be painted instead, because something outside of the area changed.
AGS_SCI_API int AgsSci_Paint(ScintillaMono *sci, unsigned char *pixels, int stride, int left, int top, int right, int bottom) {
	return sci->PaintArea(pixels, stride, left, top, right, bottom);
}

AGS_SCI_API void AgsSci_PopupPaint(ScintillaMono *sci, int window, unsigned char *pixels, int stride, int width, int height) {
	sci->PaintPopup(window, pixels, stride, width, height);
}

AGS_SCI_API void AgsSci_PopupMouse(ScintillaMono *sci, int window, int event, int x, int y) {
	sci->PopupMouse(window, static_cast<ListBoxMono::MouseEvent>(event), Point::FromInts(x, y));
}

AGS_SCI_API void AgsSci_Tick(ScintillaMono *sci, int timer) {
	sci->Tick(timer);
}

AGS_SCI_API void AgsSci_Scroll(ScintillaMono *sci, int vertical, int position) {
	sci->ScrollFromBar(vertical != 0, position);
}

/// Returns whether the key was bound to a command
AGS_SCI_API int AgsSci_Key(ScintillaMono *sci, int key, int modifiers) {
	return sci->Key(key, modifiers);
}

AGS_SCI_API void AgsSci_Text(ScintillaMono *sci, const char *text, int length) {
	sci->Text(text, length);
}

AGS_SCI_API void AgsSci_MouseDown(ScintillaMono *sci, int rightButton, int x, int y, int modifiers) {
	sci->MouseDown(rightButton != 0, Point::FromInts(x, y), modifiers);
}

AGS_SCI_API void AgsSci_MouseMove(ScintillaMono *sci, int x, int y, int modifiers) {
	sci->MouseMove(Point::FromInts(x, y), modifiers);
}

AGS_SCI_API void AgsSci_MouseUp(ScintillaMono *sci, int x, int y, int modifiers) {
	sci->MouseUp(Point::FromInts(x, y), modifiers);
}

AGS_SCI_API void AgsSci_MouseLeave(ScintillaMono *sci) {
	sci->MouseOut();
}

AGS_SCI_API void AgsSci_MouseWheel(ScintillaMono *sci, int delta, int lines, int modifiers) {
	sci->MouseWheel(delta, lines, modifiers);
}

AGS_SCI_API void AgsSci_Focus(ScintillaMono *sci, int focused) {
	sci->Focus(focused != 0);
}

AGS_SCI_API void AgsSci_Paste(ScintillaMono *sci, const char *text, int length, int shape) {
	sci->PasteText(text, length, shape);
}
