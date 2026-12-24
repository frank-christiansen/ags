using AGS.Types;
using System;
using System.Drawing;
using System.Text;

namespace AGS.Native
{
    /// <summary>
    /// Creates a game project from the contents of a compiled game; see gameimport.inl
    /// </summary>
    // TODO: originally this was meant to import strictly 2.72 games;
    // although technically it can now load game files of any version, more work is
    // required to properly fill in editor's Game object's fields depending on
    // which version is being loaded.
    internal class GameImporter
    {
        private readonly NativeReader _reader;
        private readonly Game _game = new Game();
        private int[] _options;
        private Encoding _encoding;

        public static Game Read(NativeReader reader)
        {
            GameImporter importer = new GameImporter(reader);
            importer.ReadGame();
            return importer._game;
        }

        private GameImporter(NativeReader reader)
        {
            _reader = reader;
        }

        private int GetOption(string name)
        {
            return _options[NativeMethods.GetIntConstant(name)];
        }

        private bool HasOption(string name)
        {
            return GetOption(name) != 0;
        }

        private static bool HasFlag(int flags, string name)
        {
            return (flags & NativeMethods.GetIntConstant(name)) != 0;
        }

        private void ReadGame()
        {
            ReadSettings();
            ReadPalette();

            for (int count = _reader.ReadInt(); count > 0; --count)
            {
                string name = _reader.ReadAscii();
                _game.Plugins.Add(new Plugin(name, _reader.ReadBytes()));
            }

            for (int count = _reader.ReadInt(); count > 0; --count)
            {
                string name = _reader.ReadAscii();
                _game.OldInteractionVariables.Add(new OldInteractionVariable(name, _reader.ReadInt()));
            }

            ReadViews();

            int characterCount = _reader.ReadInt();
            for (int i = 0; i < characterCount; ++i)
                _game.Characters.Add(ReadCharacter(i));
            _game.PlayerCharacter = _game.Characters[_reader.ReadInt()];

            _game.TextParser.Words.Clear();
            for (int count = _reader.ReadInt(); count > 0; --count)
            {
                TextParserWord word = new TextParserWord();
                word.WordGroup = _reader.ReadInt();
                word.Word = _reader.ReadAscii();
                word.SetWordTypeFromGroup();
                _game.TextParser.Words.Add(word);
            }

            int messageCount = _reader.ReadInt();
            for (int i = 0; i < messageCount; ++i)
                _game.GlobalMessages[i] = _reader.ReadAscii();

            _game.LipSync.Type = HasOption("OPT_LIPSYNCTEXT") ? LipSyncType.Text : LipSyncType.None;
            _game.LipSync.DefaultFrame = _reader.ReadInt();
            int lipSyncCount = _reader.ReadInt();
            for (int i = 0; i < lipSyncCount; ++i)
                _game.LipSync.CharactersPerFrame[i] = _reader.ReadAscii();

            ReadDialogs();
            ReadCursors();
            ReadFonts();

            int invItemCount = _reader.ReadInt();
            for (int i = 1; i < invItemCount; ++i)
                _game.InventoryItems.Add(ReadInventoryItem(i));

            for (int count = _reader.ReadInt(); count > 0; --count)
            {
                CustomPropertySchemaItem schemaItem = new CustomPropertySchemaItem();
                schemaItem.Name = _reader.ReadAscii(); // property name is always ASCII
                schemaItem.Description = _reader.ReadString(_encoding);
                schemaItem.DefaultValue = _reader.ReadString(_encoding);
                schemaItem.Type = (CustomPropertyType)_reader.ReadInt();
                _game.PropertySchema.PropertyDefinitions.Add(schemaItem);
            }

            int guiCount = _reader.ReadInt();
            for (int i = 0; i < guiCount; ++i)
                _game.GUIs.Add(ReadGUI(i));
        }

        private void ReadSettings()
        {
            _options = new int[_reader.ReadInt()];
            for (int i = 0; i < _options.Length; ++i)
                _options[i] = _reader.ReadInt();

            Settings settings = _game.Settings;
            settings.GameTextEncoding = GetOption("OPT_GAMETEXTENCODING") == 65001 ? "UTF-8" : "ANSI";
            _encoding = _game.TextEncoding;
            settings.AlwaysDisplayTextAsSpeech = HasOption("OPT_ALWAYSSPCH");
            settings.AntiAliasFonts = HasOption("OPT_ANTIALIASFONTS");
            settings.AntiGlideMode = HasOption("OPT_ANTIGLIDE");
            settings.AutoMoveInWalkMode = !HasOption("OPT_NOWALKMODE");
            settings.BackwardsText = HasOption("OPT_RIGHTLEFTWRITE");
            settings.ColorDepth = (GameColorDepth)_reader.ReadInt();
            settings.CompressSpritesType = (SpriteCompression)GetOption("OPT_COMPRESSSPRITES");
            settings.CrossfadeMusic = (CrossfadeSpeed)GetOption("OPT_CROSSFADEMUSIC");
            settings.DebugMode = HasOption("OPT_DEBUGMODE");
            settings.DialogOptionsBackwards = HasOption("OPT_DIALOGUPWARDS");
            settings.DialogOptionsGap = GetOption("OPT_DIALOGGAP");
            settings.DialogOptionsGUI = GetOption("OPT_DIALOGIFACE");
            settings.DialogOptionsBullet = _reader.ReadInt();
            settings.DisplayMultipleInventory = HasOption("OPT_DUPLICATEINV");
            settings.EnforceNewStrings = HasOption("OPT_STRICTSTRINGS");
            settings.EnforceNewAudio = false;
            settings.EnforceObjectBasedScript = HasOption("OPT_STRICTSCRIPTING");
            settings.FontsForHiRes = HasOption("OPT_HIRES_FONTS");
            settings.GameName = _reader.ReadAscii();
            settings.UseGlobalSpeechAnimationDelay = true; // this was always on in pre-3.0 games
            settings.UseLowResCoordinatesInScript = !HasOption("OPT_NATIVECOORDINATES");
            settings.GUIAlphaStyle = GUIAlphaStyle.Classic;
            settings.SpriteAlphaStyle = SpriteAlphaStyle.Classic;
            settings.HandleInvClicksInScript = HasOption("OPT_HANDLEINVCLICKS");
            settings.InventoryCursors = !HasOption("OPT_FIXEDINVCURSOR");
            settings.LeftToRightPrecedence = HasOption("OPT_LEFTTORIGHTEVAL");
            settings.LetterboxMode = HasOption("OPT_LETTERBOX");
            settings.MaximumScore = _reader.ReadInt();
            settings.MouseWheelEnabled = HasOption("OPT_MOUSEWHEEL");
            settings.NumberDialogOptions = HasOption("OPT_DIALOGNUMBERED") ? DialogOptionsNumbering.Normal : DialogOptionsNumbering.KeyShortcutsOnly;
            settings.PixelPerfect = HasOption("OPT_PIXPERFECT");
            settings.PlaySoundOnScore = GetOption("OPT_SCORESOUND");
            settings.Resolution = (GameResolutions)_reader.ReadInt();
            settings.RoomTransition = (RoomTransitionStyle)GetOption("OPT_FADETYPE");
            settings.SaveScreenshots = HasOption("OPT_SAVESCREENSHOT");
            settings.SkipSpeech = (SkipSpeechStyle)GetOption("OPT_NOSKIPTEXT");
            settings.SpeechPortraitSide = (SpeechPortraitSide)GetOption("OPT_PORTRAITSIDE");
            settings.SpeechStyle = (SpeechStyle)GetOption("OPT_SPEECHTYPE");
            settings.SplitResources = GetOption("OPT_SPLITRESOURCES");
            settings.TextWindowGUI = GetOption("OPT_TWCUSTOM");
            settings.ThoughtGUI = GetOption("OPT_THOUGHTGUI");
            settings.TurnBeforeFacing = HasOption("OPT_CHARTURNWHENFACE");
            settings.TurnBeforeWalking = HasOption("OPT_CHARTURNWHENWALK");
            settings.WalkInLookMode = HasOption("OPT_WALKONLOOK");
            settings.WhenInterfaceDisabled = (InterfaceDisabledAction)GetOption("OPT_DISABLEOFF");
            settings.UniqueID = _reader.ReadInt();
            settings.SaveGameFolderName = settings.GameName;
            settings.RenderAtScreenResolution = (RenderAtScreenResolution)GetOption("OPT_RENDERATSCREENRES");
            settings.AllowRelativeAssetResolutions = HasOption("OPT_RELATIVEASSETRES");
            settings.ScaleMovementSpeedWithMaskResolution = !HasOption("OPT_WALKSPEEDABSOLUTE");
            settings.UseOldKeyboardHandling = !HasOption("OPT_KEYHANDLEAPI"); // inverted, 0 for old
            settings.ScaleCharacterSpriteOffsets = HasOption("OPT_SCALECHAROFFSETS");
            settings.UseOldVoiceClipNaming = !HasOption("OPT_VOICECLIPNAMERULE"); // inverted, 0 for old
            settings.GameFPS = (GetOption("OPT_GAMEFPS") > 0) ? GetOption("OPT_GAMEFPS") : 40;
            settings.GUIHandleOnlyLeftMouseButton = HasOption("OPT_GUICONTROLMOUSEBUT");
            settings.DisplaySingleDialogOption = HasOption("OPT_DISPLAYSINGLEDIALOGOPTION");
            settings.TurnOrderPriority = (CharacterTurnOrderPriority)GetOption("OPT_TURNORDERPRIORITY");
            settings.TextBoxKeyClaimStyle = (GUITextBoxKeyClaimStyle)GetOption("OPT_TEXTBOXCLAIMSKEYS");

            InventoryHotspotMarker marker = settings.InventoryHotspotMarker;
            marker.DotColor = _reader.ReadInt();
            marker.CrosshairColor = _reader.ReadInt();
            marker.Image = _reader.ReadInt();
            marker.Style = (marker.Image != 0) ? InventoryHotspotMarkerStyle.Sprite :
                (marker.DotColor != 0) ? InventoryHotspotMarkerStyle.Crosshair : InventoryHotspotMarkerStyle.None;
        }

        private void ReadPalette()
        {
            for (int i = 0; i < 256; ++i)
            {
                _game.Palette[i].ColourType = _reader.ReadBool() ? PaletteColourType.Background : PaletteColourType.Gamewide;
                int r = _reader.ReadInt();
                int g = _reader.ReadInt();
                _game.Palette[i].Colour = Color.FromArgb(r, g, _reader.ReadInt());
            }
        }

        private void ReadViews()
        {
            IViewFolder viewFolder = FolderHelper.CreateDefaultViewFolder();
            int viewCount = _reader.ReadInt();
            for (int i = 0; i < viewCount; ++i)
            {
                AGS.Types.View view = new AGS.Types.View();
                view.Name = _reader.ReadAscii();
                view.ID = i + 1;

                int loopCount = _reader.ReadInt();
                for (int j = 0; j < loopCount; ++j)
                {
                    ViewLoop loop = new ViewLoop();
                    loop.ID = j;
                    loop.RunNextLoop = _reader.ReadBool();

                    int frameCount = _reader.ReadInt();
                    for (int k = 0; k < frameCount; ++k)
                    {
                        ViewFrame frame = new ViewFrame();
                        frame.ID = k;
                        frame.Flipped = _reader.ReadBool();
                        frame.Image = _reader.ReadInt();
                        frame.Sound = _reader.ReadInt();
                        frame.Delay = _reader.ReadInt();
                        loop.Frames.Add(frame);
                    }
                    view.Loops.Add(loop);
                }
                viewFolder.Views.Add(view);
            }
            FolderHelper.SetRootViewFolder(_game, viewFolder);
        }

        // Converts native view's index to the view ID, where 0 means "no view";
        // for historical reasons the native index 0 is not valid here either
        private static int GetOptionalViewID(int nativeView)
        {
            return (nativeView < 1) ? 0 : (nativeView + 1);
        }

        private Character ReadCharacter(int index)
        {
            Character character = new Character();
            int flags = _reader.ReadInt();
            character.ID = index;
            character.AdjustSpeedWithScaling = HasFlag(flags, "CHF_SCALEMOVESPEED");
            character.AdjustVolumeWithScaling = HasFlag(flags, "CHF_SCALEVOLUME");
            character.Clickable = !HasFlag(flags, "CHF_NOINTERACT");
            character.DiagonalLoops = !HasFlag(flags, "CHF_NODIAGONAL");
            character.Solid = !HasFlag(flags, "CHF_NOBLOCKING");
            character.TurnBeforeWalking = !HasFlag(flags, "CHF_NOTURNWHENWALK");
            character.TurnWhenFacing = HasFlag(flags, "CHF_TURNWHENFACE");
            character.UseRoomAreaLighting = !HasFlag(flags, "CHF_NOLIGHTING");
            character.UseRoomAreaScaling = !HasFlag(flags, "CHF_MANUALSCALING");
            character.AnimationDelay = _reader.ReadInt();
            character.BlinkingView = GetOptionalViewID(_reader.ReadInt());
            character.IdleView = GetOptionalViewID(_reader.ReadInt());
            int walkSpeed = _reader.ReadInt();
            int walkSpeedY = _reader.ReadInt();
            character.MovementSpeed = walkSpeed;
            character.MovementSpeedX = walkSpeed;
            character.MovementSpeedY = walkSpeedY;
            character.UniformMovementSpeed = (walkSpeedY == NativeMethods.GetIntConstant("UNIFORM_WALK_SPEED"));
            character.NormalView = _reader.ReadInt() + 1;
            character.RealName = _reader.ReadAscii();
            character.ScriptName = _reader.ReadAscii();
            character.SpeechColor = _reader.ReadInt();
            character.SpeechView = GetOptionalViewID(_reader.ReadInt());
            character.StartingRoom = _reader.ReadInt();
            character.StartX = _reader.ReadInt();
            character.StartY = _reader.ReadInt();
            character.ThinkingView = GetOptionalViewID(_reader.ReadInt());
            RoomConverter.ReadProperties(_reader, character.Properties, _encoding);
            InteractionConverter.Read(_reader, character.Interactions, string.Format("character{0}_", index), _game, 3);
            return character;
        }

        private void ReadDialogs()
        {
            int dialogCount = _reader.ReadInt();
            for (int i = 0; i < dialogCount; ++i)
            {
                Dialog dialog = new Dialog();
                dialog.ID = i;
                int optionCount = _reader.ReadInt();
                for (int j = 0; j < optionCount; ++j)
                {
                    DialogOption option = new DialogOption();
                    option.ID = j + 1;
                    option.Text = _reader.ReadAscii();
                    option.Say = _reader.ReadBool();
                    option.Show = _reader.ReadBool();
                    dialog.Options.Add(option);
                }
                dialog.Name = _reader.ReadAscii();
                dialog.Script = _reader.ReadString(_encoding);
                dialog.ShowTextParser = _reader.ReadBool();
                _game.Dialogs.Add(dialog);
            }
        }

        private void ReadCursors()
        {
            int cursorCount = _reader.ReadInt();
            for (int i = 0; i < cursorCount; ++i)
            {
                MouseCursor cursor = new MouseCursor();
                int view = _reader.ReadInt();
                int flags = _reader.ReadInt();
                cursor.ID = i;
                cursor.Animate = (view >= 0);
                cursor.AnimateOnlyOnHotspots = HasFlag(flags, "MCF_HOTSPOT");
                cursor.AnimateOnlyWhenMoving = HasFlag(flags, "MCF_ANIMMOVE");
                cursor.StandardMode = HasFlag(flags, "MCF_STANDARD");
                cursor.View = Math.Max(0, view + 1);
                cursor.Image = _reader.ReadInt();
                cursor.HotspotX = _reader.ReadInt();
                cursor.HotspotY = _reader.ReadInt();
                cursor.Name = _reader.ReadAscii();
                _game.Cursors.Add(cursor);
            }
        }

        private void ReadFonts()
        {
            int fontCount = _reader.ReadInt();
            for (int i = 0; i < fontCount; ++i)
            {
                AGS.Types.Font font = new AGS.Types.Font();
                font.ID = i;
                int outline = _reader.ReadInt();
                font.OutlineFont = Math.Max(0, outline);
                font.OutlineStyle = (outline == -1) ? FontOutlineStyle.None :
                    (outline == NativeMethods.GetIntConstant("FONT_OUTLINE_AUTO")) ? FontOutlineStyle.Automatic :
                    FontOutlineStyle.UseOutlineFont;
                font.PointSize = _reader.ReadInt();
                font.Name = string.Format("Font {0}", i);
                _game.Fonts.Add(font);
            }
        }

        private InventoryItem ReadInventoryItem(int index)
        {
            InventoryItem item = new InventoryItem();
            item.ID = index;
            item.Image = _reader.ReadInt();
            item.CursorImage = item.Image;
            item.Description = _reader.ReadAscii();
            item.HotspotX = _reader.ReadInt();
            item.HotspotY = _reader.ReadInt();
            item.Name = _reader.ReadAscii();
            item.PlayerStartsWithItem = _reader.ReadBool();
            RoomConverter.ReadProperties(_reader, item.Properties, _encoding);
            InteractionConverter.Read(_reader, item.Interactions, string.Format("inventory{0}_", index), _game, 5);
            return item;
        }

        private GUI ReadGUI(int index)
        {
            GUI gui;
            bool isTextWindow = _reader.ReadBool();
            int foreColor = _reader.ReadInt();
            if (isTextWindow)
            {
                TextWindowGUI twGui = new TextWindowGUI();
                twGui.Controls.Clear();  // we'll add our own edges
                twGui.TextColor = foreColor;
                gui = twGui;
            }
            else
            {
                NormalGUI normalGui = new NormalGUI(1, 1);
                normalGui.Clickable = _reader.ReadBool();
                normalGui.Visible = _reader.ReadBool();
                normalGui.Left = _reader.ReadInt();
                normalGui.Top = _reader.ReadInt();
                normalGui.Width = _reader.ReadInt();
                normalGui.Height = _reader.ReadInt();
                normalGui.PopupYPos = _reader.ReadInt();
                normalGui.PopupStyle = (GUIPopupStyle)_reader.ReadInt();
                normalGui.ZOrder = _reader.ReadInt();
                normalGui.OnClick = _reader.ReadAscii();
                normalGui.BorderColor = foreColor;
                gui = normalGui;
            }
            gui.BackgroundColor = _reader.ReadInt();
            gui.BackgroundImage = _reader.ReadInt();
            gui.ID = index;
            gui.Name = _reader.ReadAscii();

            int controlCount = _reader.ReadInt();
            for (int i = 0; i < controlCount; ++i)
            {
                GUIControl control = ReadControl(isTextWindow);
                control.Parent = gui;
                control.ID = i;
                gui.Controls.Add(control);
            }
            return gui;
        }

        private GUIControl ReadControl(bool isTextWindow)
        {
            GUIControl newControl;
            int type = _reader.ReadInt();
            if (type == NativeMethods.GetIntConstant("GOBJ_BUTTON"))
            {
                int image = _reader.ReadInt();
                if (isTextWindow)
                {
                    GUITextWindowEdge edge = new GUITextWindowEdge();
                    edge.Image = image;
                    newControl = edge;
                }
                else
                {
                    GUIButton button = new GUIButton();
                    button.Image = image;
                    button.TextColor = _reader.ReadInt();
                    button.TextOutlineColor = _reader.ReadInt();
                    button.Font = _reader.ReadInt();
                    button.MouseoverImage = _reader.ReadInt();
                    button.PushedImage = _reader.ReadInt();
                    button.TextAlignment = (FrameAlignment)_reader.ReadInt();
                    button.WrapText = _reader.ReadBool();
                    button.ClickAction = (GUIClickAction)_reader.ReadInt();
                    button.NewModeNumber = _reader.ReadInt();
                    button.ClipImage = _reader.ReadBool();
                    button.Text = _reader.ReadString(_encoding);
                    button.OnClick = _reader.ReadAscii();
                    newControl = button;
                }
            }
            else if (type == NativeMethods.GetIntConstant("GOBJ_LABEL"))
            {
                GUILabel label = new GUILabel();
                label.TextColor = _reader.ReadInt();
                label.TextOutlineColor = _reader.ReadInt();
                label.Font = _reader.ReadInt();
                label.TextAlignment = (FrameAlignment)_reader.ReadInt();
                label.Text = _reader.ReadString(_encoding);
                newControl = label;
            }
            else if (type == NativeMethods.GetIntConstant("GOBJ_TEXTBOX"))
            {
                GUITextBox textbox = new GUITextBox();
                textbox.TextColor = _reader.ReadInt();
                textbox.TextOutlineColor = _reader.ReadInt();
                textbox.TextAlignment = (FrameAlignment)_reader.ReadInt();
                textbox.Font = _reader.ReadInt();
                textbox.Text = _reader.ReadString(_encoding);
                textbox.OnActivate = _reader.ReadAscii();
                newControl = textbox;
            }
            else if (type == NativeMethods.GetIntConstant("GOBJ_LISTBOX"))
            {
                GUIListBox listbox = new GUIListBox();
                listbox.TextColor = _reader.ReadInt();
                listbox.TextOutlineColor = _reader.ReadInt();
                listbox.Font = _reader.ReadInt();
                listbox.SelectedTextColor = _reader.ReadInt();
                listbox.SelectedBackgroundColor = _reader.ReadInt();
                listbox.TextAlignment = (HorizontalAlignment)_reader.ReadInt();
                listbox.ShowBorder = _reader.ReadBool();
                listbox.ShowScrollArrows = _reader.ReadBool();
                listbox.Translated = _reader.ReadBool();
                listbox.OnSelectionChanged = _reader.ReadAscii();
                newControl = listbox;
            }
            else if (type == NativeMethods.GetIntConstant("GOBJ_SLIDER"))
            {
                GUISlider slider = new GUISlider();
                slider.MinValue = _reader.ReadInt();
                slider.MaxValue = _reader.ReadInt();
                slider.Value = _reader.ReadInt();
                slider.HandleImage = _reader.ReadInt();
                slider.HandleOffset = _reader.ReadInt();
                slider.BackgroundImage = _reader.ReadInt();
                slider.OnChange = _reader.ReadAscii();
                newControl = slider;
            }
            else
            {
                GUIInventory invwindow = new GUIInventory();
                invwindow.CharacterID = _reader.ReadInt();
                invwindow.ItemWidth = _reader.ReadInt();
                invwindow.ItemHeight = _reader.ReadInt();
                newControl = invwindow;
            }

            newControl.Width = _reader.ReadInt();
            newControl.Height = _reader.ReadInt();
            newControl.Left = _reader.ReadInt();
            newControl.Top = _reader.ReadInt();
            newControl.ZOrder = _reader.ReadInt();
            newControl.Clickable = _reader.ReadBool();
            newControl.Enabled = _reader.ReadBool();
            newControl.Visible = _reader.ReadBool();
            newControl.Name = _reader.ReadAscii();
            return newControl;
        }
    }
}
