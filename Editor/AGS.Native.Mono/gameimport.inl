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
// Import of the compiled games. Writes game's contents in the order in which
// these are read by GameImporter.cs.
//
//=============================================================================

static void WriteGUIControl(GUIMain &gui, int index)
{
    Common::GUIObject *obj = gui.GetControl(index);
    const Common::GUIControlType type = gui.GetControlType(index);
    data_out.Int(type);
    switch (type)
    {
    case Common::kGUIButton:
    {
        const GUIButton *btn = static_cast<GUIButton*>(obj);
        data_out.Int(btn->GetNormalImage());
        if (gui.IsTextWindow())
            break;
        data_out.Int(btn->GetTextColor());
        data_out.Int(btn->GetTextOutlineColor());
        data_out.Int(btn->GetFont());
        data_out.Int(btn->GetMouseOverImage());
        data_out.Int(btn->GetPushedImage());
        data_out.Int(btn->GetTextAlignment());
        data_out.Bool(btn->IsWrapText());
        data_out.Int(btn->GetClickAction(Common::kGUIClickLeft));
        data_out.Int(btn->GetClickData(Common::kGUIClickLeft));
        data_out.Bool(btn->IsClippingImage());
        data_out.Str(btn->GetText());
        data_out.Str(btn->GetEventHandler(0));
        break;
    }
    case Common::kGUILabel:
    {
        const GUILabel *label = static_cast<GUILabel*>(obj);
        data_out.Int(label->GetTextColor());
        data_out.Int(label->GetTextOutlineColor());
        data_out.Int(label->GetFont());
        data_out.Int(label->GetTextAlignment());
        data_out.Str(label->GetText());
        break;
    }
    case Common::kGUITextBox:
    {
        const GUITextBox *textbox = static_cast<GUITextBox*>(obj);
        data_out.Int(textbox->GetTextColor());
        data_out.Int(textbox->GetTextOutlineColor());
        data_out.Int(textbox->GetTextAlignment());
        data_out.Int(textbox->GetFont());
        data_out.Str(textbox->GetText());
        data_out.Str(textbox->GetEventHandler(0));
        break;
    }
    case Common::kGUIListBox:
    {
        const GUIListBox *listbox = static_cast<GUIListBox*>(obj);
        data_out.Int(listbox->GetTextColor());
        data_out.Int(listbox->GetTextOutlineColor());
        data_out.Int(listbox->GetFont());
        data_out.Int(listbox->GetSelectedTextColor());
        data_out.Int(listbox->GetSelectedBgColor());
        data_out.Int(listbox->GetTextAlignment());
        data_out.Bool(listbox->IsShowBorder());
        data_out.Bool(listbox->ShouldShowScrollArrows());
        data_out.Bool(listbox->IsTranslated());
        data_out.Str(listbox->GetEventHandler(0));
        break;
    }
    case Common::kGUISlider:
    {
        const GUISlider *slider = static_cast<GUISlider*>(obj);
        data_out.Int(slider->GetMinValue());
        data_out.Int(slider->GetMaxValue());
        data_out.Int(slider->GetValue());
        data_out.Int(slider->GetHandleImage());
        data_out.Int(slider->GetHandleOffset());
        data_out.Int(slider->GetBgImage());
        data_out.Str(slider->GetEventHandler(0));
        break;
    }
    case Common::kGUIInvWindow:
    {
        const GUIInvWindow *inv = static_cast<GUIInvWindow*>(obj);
        data_out.Int(inv->GetCharacterID());
        data_out.Int(inv->GetItemWidth());
        data_out.Int(inv->GetItemHeight());
        break;
    }
    default:
        throw std::runtime_error("Unknown control type found: " + std::to_string(type));
    }

    const ::Size size = obj->GetSize();
    data_out.Int(std::max(1, size.Width));
    data_out.Int(std::max(1, size.Height));
    data_out.Int(obj->GetX());
    data_out.Int(obj->GetY());
    data_out.Int(obj->GetZOrder());
    data_out.Bool(obj->IsClickable());
    data_out.Bool(obj->IsEnabled());
    data_out.Bool(obj->IsVisible());
    data_out.Str(obj->GetName());
}

static void WriteGUI(GUIMain &gui)
{
    data_out.Bool(gui.IsTextWindow());
    data_out.Int(gui.GetFgColor());
    if (!gui.IsTextWindow())
    {
        data_out.Bool(gui.IsClickable());
        data_out.Bool(gui.IsVisible());
        data_out.Int(gui.GetX());
        data_out.Int(gui.GetY());
        data_out.Int(std::max(1, static_cast<int>(gui.GetWidth())));
        data_out.Int(std::max(1, static_cast<int>(gui.GetHeight())));
        data_out.Int(gui.GetPopupAtY());
        data_out.Int(gui.GetPopupStyle());
        data_out.Int(gui.GetZOrder());
        data_out.Str(gui.GetOnClickHandler());
    }
    data_out.Int(gui.GetBgColor());
    data_out.Int(gui.GetBgImage());
    data_out.Str(gui.GetName());
    data_out.Int(gui.GetControlCount());
    for (int i = 0; i < gui.GetControlCount(); ++i)
        WriteGUIControl(gui, i);
}

static void WriteCharacter(int index)
{
    const auto &chr = thisgame.chars[index];
    data_out.Int(chr.flags);
    data_out.Int(chr.animspeed);
    data_out.Int(chr.blinkview);
    data_out.Int(chr.idleview);
    data_out.Int(chr.walkspeed);
    data_out.Int(chr.walkspeed_y);
    data_out.Int(chr.defview);
    data_out.Str(thisgame.chars2[index].name_new);
    data_out.Str(thisgame.chars2[index].scrname_new);
    data_out.Int(chr.talkcolor);
    data_out.Int(chr.talkview);
    data_out.Int(chr.room);
    data_out.Int(chr.x);
    data_out.Int(chr.y);
    data_out.Int(chr.thinkview);
    // Custom properties are only for 2.6.0 and higher
    if (thisgame.gamedataver >= kGameVersion_260)
        WriteProperties(thisgame.charProps[index]);
    else
        WriteProperties(StringIMap());
    WriteInteractions(static_cast<size_t>(index) < thisgame.intrChar.size() ? thisgame.intrChar[index].get() : nullptr);
}

static void WriteGame()
{
    data_out.Clear();

    data_out.Int(OPT_HIGHESTOPTION + 1);
    for (int i = 0; i <= OPT_HIGHESTOPTION; ++i)
        data_out.Int(thisgame.options[i]);
    data_out.Int(thisgame.color_depth);
    data_out.Int(thisgame.dialog_bullet);
    data_out.Str(thisgame.gamename);
    data_out.Int(thisgame.totalscore);
    data_out.Int(thisgame.GetResolutionType());
    data_out.Int(thisgame.uniqueid);
    data_out.Int(thisgame.inv_hot_color);
    data_out.Int(thisgame.inv_hot_cross_color);
    data_out.Int(thisgame.inv_hot_sprite);

    for (int i = 0; i < 256; ++i)
    {
        data_out.Bool(thisgame.paluses[i] == PAL_BACKGROUND);
        data_out.Int(palette[i].r * 4);
        data_out.Int(palette[i].g * 4);
        data_out.Int(palette[i].b * 4);
    }

    data_out.Int(static_cast<int>(thisgamePlugins.size()));
    for (const auto &plugin : thisgamePlugins)
    {
        data_out.Str(plugin.Name);
        data_out.Bytes(plugin.Data.data(), plugin.Data.size());
    }

    data_out.Int(thisgame.numIntrVars);
    for (int i = 0; i < thisgame.numIntrVars; ++i)
    {
        data_out.Str(thisgame.intrVars[i].Name);
        data_out.Int(thisgame.intrVars[i].Value);
    }

    data_out.Int(thisgame.numviews);
    for (int i = 0; i < thisgame.numviews; ++i)
    {
        data_out.Str(thisgame.viewNames[i]);
        data_out.Int(newViews[i].numLoops);
        for (int j = 0; j < newViews[i].numLoops; ++j)
        {
            const auto &loop = newViews[i].loops[j];
            data_out.Bool((loop.flags & LOOPFLAG_RUNNEXTLOOP) != 0);
            data_out.Int(loop.numFrames);
            for (int k = 0; k < loop.numFrames; ++k)
            {
                data_out.Bool((loop.frames[k].flags & VFLG_FLIPSPRITE) != 0);
                data_out.Int(loop.frames[k].pic);
                data_out.Int(loop.frames[k].sound);
                data_out.Int(loop.frames[k].speed);
            }
        }
    }

    data_out.Int(thisgame.numcharacters);
    for (int i = 0; i < thisgame.numcharacters; ++i)
        WriteCharacter(i);
    data_out.Int(thisgame.playercharacter);

    // Sort words in the order of word ID + alphabetically
    std::vector<std::pair<uint16_t, AGSString>> sorted_words;
    if (thisgame.dict)
    {
        for (const auto &word : thisgame.dict->GetWords())
            sorted_words.push_back(std::make_pair(word.second, word.first));
    }
    std::sort(sorted_words.begin(), sorted_words.end(),
        [](const std::pair<uint16_t, AGSString> &w1, const std::pair<uint16_t, AGSString> &w2)
        { return (w1.first < w2.first) || ((w1.first == w2.first) && (w1.second.CompareNoCase(w2.second) < 0)); });
    data_out.Int(static_cast<int>(sorted_words.size()));
    for (const auto &word : sorted_words)
    {
        data_out.Int(word.first);
        data_out.Str(word.second);
    }

    data_out.Int(MAXGLOBALMES);
    for (int i = 0; i < MAXGLOBALMES; ++i)
        data_out.Str(thisgame.messages[i]);

    data_out.Int(thisgame.default_lipsync_frame);
    data_out.Int(MAXLIPSYNCFRAMES);
    for (int i = 0; i < MAXLIPSYNCFRAMES; ++i)
        data_out.Str(thisgame.lipSyncFrameLetters[i]);

    data_out.Int(thisgame.numdialog);
    for (int i = 0; i < thisgame.numdialog; ++i)
    {
        data_out.Int(dialog[i].GetOptionCount());
        for (int j = 0; j < static_cast<int>(dialog[i].GetOptionCount()); ++j)
        {
            data_out.Str(dialog[i].Options[j].Text);
            data_out.Bool((dialog[i].Options[j].Flags & DFLG_NOREPEAT) == 0);
            data_out.Bool((dialog[i].Options[j].Flags & DFLG_ON) != 0);
        }
        data_out.Str(thisgame.dialogScriptNames[i]);
        data_out.Str(static_cast<size_t>(i) < dlgscript.size() ? dlgscript[i] : AGSString());
        data_out.Bool((dialog[i].Flags & DTFLG_SHOWPARSER) != 0);
    }

    data_out.Int(thisgame.numcursors);
    for (int i = 0; i < thisgame.numcursors; ++i)
    {
        const auto &cursor = thisgame.mcurs[i];
        data_out.Int(cursor.view);
        data_out.Int(cursor.flags);
        data_out.Int(cursor.pic);
        data_out.Int(cursor.hotx);
        data_out.Int(cursor.hoty);
        data_out.Str(cursor.name);
    }

    data_out.Int(thisgame.numfonts);
    for (int i = 0; i < thisgame.numfonts; ++i)
    {
        data_out.Int(thisgame.fonts[i].Outline);
        data_out.Int(thisgame.fonts[i].Size);
    }

    data_out.Int(thisgame.numinvitems);
    for (int i = 1; i < thisgame.numinvitems; ++i)
    {
        const auto &item = thisgame.invinfo[i];
        data_out.Int(item.pic);
        data_out.Str(item.name);
        data_out.Int(item.hotx);
        data_out.Int(item.hoty);
        data_out.Str(thisgame.invScriptNames[i]);
        data_out.Bool((item.flags & IFLG_STARTWITH) != 0);
        WriteProperties(thisgame.invProps[i]);
        WriteInteractions(thisgame.intrInv[i].get());
    }

    data_out.Int(static_cast<int>(thisgame.propSchema.size()));
    for (const auto &prop : thisgame.propSchema)
    {
        data_out.Str(prop.second.Name);
        data_out.Str(prop.second.Description);
        data_out.Str(prop.second.DefaultValue);
        data_out.Int(prop.second.Type);
    }

    AGS::Common::GUIRefCollection guictrl_refs(guibuts, guiinv, guilabels, guilist, guislider, guitext);
    data_out.Int(thisgame.numgui);
    for (int i = 0; i < thisgame.numgui; ++i)
    {
        guis[i].RebuildArray(guictrl_refs);
        WriteGUI(guis[i]);
    }
}

AGSAPI bool AgsNative_ImportGame(const char *filename)
{
    return Guard([=] {
        ThrowOnError(load_dta_file_into_thisgame(filename));
        loaded_game_file_version = kGameVersion_Current;
        WriteGame();
        free_old_game_data();
    });
}
