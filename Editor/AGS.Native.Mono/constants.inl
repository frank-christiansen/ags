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
// Table of the native constants, available to the Editor.
// NOTE: keep in sync with NativeMethods::GetNativeConstant from AGS.Native.
//
//=============================================================================

struct NativeConstant
{
    const char *Name;
    int Value;
};

static const NativeConstant native_constants[] = {
    { "GAME_DATA_VERSION_CURRENT", static_cast<int>(kGameVersion_Current) },
    { "MAX_GUID_LENGTH", static_cast<int>(MAX_GUID_LENGTH) },
    { "MAX_SG_EXT_LENGTH", static_cast<int>(MAX_SG_EXT_LENGTH) },
    { "MAX_SG_FOLDER_LEN", static_cast<int>(LEGACY_MAX_SG_FOLDER_LEN) },
    { "MAX_SCRIPT_NAME_LEN", static_cast<int>(LEGACY_MAX_SCRIPT_NAME_LEN) },
    { "FFLG_SIZEMULTIPLIER", static_cast<int>(FFLG_SIZEMULTIPLIER) },
    { "IFLG_STARTWITH", static_cast<int>(IFLG_STARTWITH) },
    { "MCF_ANIMMOVE", static_cast<int>(MCF_ANIMMOVE) },
    { "MCF_STANDARD", static_cast<int>(MCF_STANDARD) },
    { "MCF_HOTSPOT", static_cast<int>(MCF_HOTSPOT) },
    { "CHF_MANUALSCALING", static_cast<int>(CHF_MANUALSCALING) },
    { "CHF_NOINTERACT", static_cast<int>(CHF_NOINTERACT) },
    { "CHF_NODIAGONAL", static_cast<int>(CHF_NODIAGONAL) },
    { "CHF_NOLIGHTING", static_cast<int>(CHF_NOLIGHTING) },
    { "CHF_NOTURNWHENWALK", static_cast<int>(CHF_NOTURNWHENWALK) },
    { "CHF_NOBLOCKING", static_cast<int>(CHF_NOBLOCKING) },
    { "CHF_SCALEMOVESPEED", static_cast<int>(CHF_SCALEMOVESPEED) },
    { "CHF_SCALEVOLUME", static_cast<int>(CHF_SCALEVOLUME) },
    { "CHF_ANTIGLIDE", static_cast<int>(CHF_ANTIGLIDE) },
    { "CHF_TURNWHENFACE", static_cast<int>(CHF_TURNWHENFACE) },
    { "DFLG_ON", static_cast<int>(DFLG_ON) },
    { "DFLG_NOREPEAT", static_cast<int>(DFLG_NOREPEAT) },
    { "DTFLG_SHOWPARSER", static_cast<int>(DTFLG_SHOWPARSER) },
    { "FONT_OUTLINE_AUTO", static_cast<int>(FONT_OUTLINE_AUTO) },
    { "MAX_STATIC_SPRITES", static_cast<int>(MAX_STATIC_SPRITES) },
    { "MAX_INV", static_cast<int>(MAX_INV) },
    { "MAXLIPSYNCFRAMES", static_cast<int>(MAXLIPSYNCFRAMES) },
    { "MAXGLOBALMES", static_cast<int>(MAXGLOBALMES) },
    { "LEGACY_MAXTOPICOPTIONS", static_cast<int>(LEGACY_MAXTOPICOPTIONS) },
    { "UNIFORM_WALK_SPEED", static_cast<int>(UNIFORM_WALK_SPEED) },
    { "GAME_RESOLUTION_CUSTOM", static_cast<int>(kGameResolution_Custom) },
    { "SPF_VAR_RESOLUTION", static_cast<int>(SPF_VAR_RESOLUTION) },
    { "SPF_HIRES", static_cast<int>(SPF_HIRES) },
    { "SPF_ALPHACHANNEL", static_cast<int>(SPF_ALPHACHANNEL) },
    { "LOOPFLAG_RUNNEXTLOOP", static_cast<int>(LOOPFLAG_RUNNEXTLOOP) },
    { "VFLG_FLIPSPRITE", static_cast<int>(VFLG_FLIPSPRITE) },
    { "GUIMAGIC", static_cast<int>(GUIMAGIC) },
    { "SAVEBUFFERSIZE", static_cast<int>(PLUGIN_SAVEBUFFERSIZE) },
    { "GUIMAIN_CLICKABLE", static_cast<int>(Common::kGUIMain_Clickable) },
    { "GUIMAIN_VISIBLE", static_cast<int>(Common::kGUIMain_Visible) },
    { "GUIF_ENABLED", static_cast<int>(Common::kGUICtrl_Enabled) },
    { "GUIF_CLICKABLE", static_cast<int>(Common::kGUICtrl_Clickable) },
    { "GUIF_VISIBLE", static_cast<int>(Common::kGUICtrl_Visible) },
    { "GUIF_CLIP", static_cast<int>(Common::kGUICtrl_Clip) },
    { "GUIF_TRANSLATED", static_cast<int>(Common::kGUICtrl_Translated) },
    { "GUIF_WRAPTEXT", static_cast<int>(Common::kGUICtrl_WrapText) },
    { "GUIF_SHOWBORDER", static_cast<int>(Common::kGUICtrl_ShowBorder) },
    { "GUIF_SOLIDBACK", static_cast<int>(Common::kGUICtrl_SolidBack) },
    { "GBUTF_DYNAMICCOLORS", static_cast<int>(Common::kButton_DynamicColors) },
    { "GBUTF_FLATSTYLE", static_cast<int>(Common::kButton_FlatStyle) },
    { "GLF_SHOWBORDER", static_cast<int>(Common::kListBox_ShowBorder) },
    { "GLF_SHOWARROWS", static_cast<int>(Common::kListBox_ShowArrows) },
    { "GUI_POPUP_MODAL", static_cast<int>(Common::kGUIPopupModal) },
    { "GUIMAIN_TEXTWINDOW", static_cast<int>(Common::kGUIMain_TextWindow) },
    { "GUIMAIN_LEGACYTEXTWINDOW", static_cast<int>(Common::kGUIMain_LegacyTextWindow) },
    { "GTF_SHOWBORDER", static_cast<int>(Common::kTextBox_ShowBorder) },
    { "GOBJ_BUTTON", static_cast<int>(Common::kGUIButton) },
    { "GOBJ_LABEL", static_cast<int>(Common::kGUILabel) },
    { "GOBJ_INVENTORY", static_cast<int>(Common::kGUIInvWindow) },
    { "GOBJ_SLIDER", static_cast<int>(Common::kGUISlider) },
    { "GOBJ_TEXTBOX", static_cast<int>(Common::kGUITextBox) },
    { "GOBJ_LISTBOX", static_cast<int>(Common::kGUIListBox) },
    { "TEXTWINDOW_PADDING_DEFAULT", static_cast<int>(TEXTWINDOW_PADDING_DEFAULT) },
    { "GUI_VERSION_CURRENT", static_cast<int>(kGuiVersion_Current) },
    { "CUSTOM_PROPERTY_SCHEMA_VERSION", static_cast<int>(AGS::Common::kPropertyVersion_Current) },
    { "FFLG_LOGICALNOMINALHEIGHT", static_cast<int>(FFLG_LOGICALNOMINALHEIGHT) },
    { "FFLG_LOGICALCUSTOMHEIGHT", static_cast<int>(FFLG_LOGICALCUSTOMHEIGHT) },
    { "FFLG_ASCENDERFIXUP", static_cast<int>(FFLG_ASCENDERFIXUP) },
    { "OPT_DEBUGMODE", static_cast<int>(OPT_DEBUGMODE) },
    { "OPT_WALKONLOOK", static_cast<int>(OPT_WALKONLOOK) },
    { "OPT_DIALOGIFACE", static_cast<int>(OPT_DIALOGIFACE) },
    { "OPT_ANTIGLIDE", static_cast<int>(OPT_ANTIGLIDE) },
    { "OPT_TWCUSTOM", static_cast<int>(OPT_TWCUSTOM) },
    { "OPT_DIALOGGAP", static_cast<int>(OPT_DIALOGGAP) },
    { "OPT_NOSKIPTEXT", static_cast<int>(OPT_NOSKIPTEXT) },
    { "OPT_DISABLEOFF", static_cast<int>(OPT_DISABLEOFF) },
    { "OPT_ALWAYSSPCH", static_cast<int>(OPT_ALWAYSSPCH) },
    { "OPT_SPEECHTYPE", static_cast<int>(OPT_SPEECHTYPE) },
    { "OPT_PIXPERFECT", static_cast<int>(OPT_PIXPERFECT) },
    { "OPT_NOWALKMODE", static_cast<int>(OPT_NOWALKMODE) },
    { "OPT_LETTERBOX", static_cast<int>(OPT_LETTERBOX) },
    { "OPT_FIXEDINVCURSOR", static_cast<int>(OPT_FIXEDINVCURSOR) },
    { "OPT_HIRES_FONTS", static_cast<int>(OPT_HIRES_FONTS) },
    { "OPT_SPLITRESOURCES", static_cast<int>(OPT_SPLITRESOURCES) },
    { "OPT_CHARTURNWHENWALK", static_cast<int>(OPT_CHARTURNWHENWALK) },
    { "OPT_FADETYPE", static_cast<int>(OPT_FADETYPE) },
    { "OPT_HANDLEINVCLICKS", static_cast<int>(OPT_HANDLEINVCLICKS) },
    { "OPT_MOUSEWHEEL", static_cast<int>(OPT_MOUSEWHEEL) },
    { "OPT_DIALOGNUMBERED", static_cast<int>(OPT_DIALOGNUMBERED) },
    { "OPT_DIALOGUPWARDS", static_cast<int>(OPT_DIALOGUPWARDS) },
    { "OPT_ANTIALIASFONTS", static_cast<int>(OPT_ANTIALIASFONTS) },
    { "OPT_THOUGHTGUI", static_cast<int>(OPT_THOUGHTGUI) },
    { "OPT_CHARTURNWHENFACE", static_cast<int>(OPT_CHARTURNWHENFACE) },
    { "OPT_RIGHTLEFTWRITE", static_cast<int>(OPT_RIGHTLEFTWRITE) },
    { "OPT_DUPLICATEINV", static_cast<int>(OPT_DUPLICATEINV) },
    { "OPT_SAVESCREENSHOT", static_cast<int>(OPT_SAVESCREENSHOT) },
    { "OPT_SAVESCREENSHOTLAYER", static_cast<int>(OPT_SAVESCREENSHOTLAYER) },
    { "OPT_PORTRAITSIDE", static_cast<int>(OPT_PORTRAITSIDE) },
    { "OPT_STRICTSCRIPTING", static_cast<int>(OPT_STRICTSCRIPTING) },
    { "OPT_LEFTTORIGHTEVAL", static_cast<int>(OPT_LEFTTORIGHTEVAL) },
    { "OPT_COMPRESSSPRITES", static_cast<int>(OPT_COMPRESSSPRITES) },
    { "OPT_STRICTSTRINGS", static_cast<int>(OPT_STRICTSTRINGS) },
    { "OPT_NEWGUIALPHA", static_cast<int>(OPT_NEWGUIALPHA) },
    { "OPT_RUNGAMEDLGOPTS", static_cast<int>(OPT_RUNGAMEDLGOPTS) },
    { "OPT_NATIVECOORDINATES", static_cast<int>(OPT_NATIVECOORDINATES) },
    { "OPT_GLOBALTALKANIMSPD", static_cast<int>(OPT_GLOBALTALKANIMSPD) },
    { "OPT_SPRITEALPHA", static_cast<int>(OPT_SPRITEALPHA) },
    { "OPT_SAFEFILEPATHS", static_cast<int>(OPT_SAFEFILEPATHS) },
    { "OPT_DIALOGOPTIONSAPI", static_cast<int>(OPT_DIALOGOPTIONSAPI) },
    { "OPT_BASESCRIPTAPI", static_cast<int>(OPT_BASESCRIPTAPI) },
    { "OPT_SCRIPTCOMPATLEV", static_cast<int>(OPT_SCRIPTCOMPATLEV) },
    { "OPT_RENDERATSCREENRES", static_cast<int>(OPT_RENDERATSCREENRES) },
    { "OPT_RELATIVEASSETRES", static_cast<int>(OPT_RELATIVEASSETRES) },
    { "OPT_WALKSPEEDABSOLUTE", static_cast<int>(OPT_WALKSPEEDABSOLUTE) },
    { "OPT_CLIPGUICONTROLS", static_cast<int>(OPT_CLIPGUICONTROLS) },
    { "OPT_GAMETEXTENCODING", static_cast<int>(OPT_GAMETEXTENCODING) },
    { "OPT_KEYHANDLEAPI", static_cast<int>(OPT_KEYHANDLEAPI) },
    { "OPT_SCALECHAROFFSETS", static_cast<int>(OPT_SCALECHAROFFSETS) },
    { "OPT_VOICECLIPNAMERULE", static_cast<int>(OPT_VOICECLIPNAMERULE) },
    { "OPT_GAMEFPS", static_cast<int>(OPT_GAMEFPS) },
    { "OPT_GUICONTROLMOUSEBUT", static_cast<int>(OPT_GUICONTROLMOUSEBUT) },
    { "OPT_DISPLAYSINGLEDIALOGOPTION", static_cast<int>(OPT_DISPLAYSINGLEDIALOGOPTION) },
    { "OPT_TURNORDERPRIORITY", static_cast<int>(OPT_TURNORDERPRIORITY) },
    { "OPT_TEXTBOXCLAIMSKEYS", static_cast<int>(OPT_TEXTBOXCLAIMSKEYS) },
    { "OPT_LIPSYNCTEXT", static_cast<int>(OPT_LIPSYNCTEXT) },
};

AGSAPI bool AgsNative_GetIntConstant(const char *name, int *value)
{
    for (const auto &c : native_constants)
    {
        if (strcmp(c.Name, name) == 0)
        {
            *value = c.Value;
            return true;
        }
    }
    return false;
}

AGSAPI const char *AgsNative_GetStringConstant(const char *name)
{
    if (strcmp(name, "GAME_FILE_SIG") == 0) return AGS::Common::MainGameSource::Signature.GetCStr();
    if (strcmp(name, "SPRSET_NAME") == 0) return sprsetname;
    if (strcmp(name, "PASSWORD_ENC_STRING") == 0) return AGS::Common::EncryptPassword;
    return nullptr;
}
