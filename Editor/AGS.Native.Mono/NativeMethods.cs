using AGS.Types;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace AGS.Native
{
    /// <summary>
    /// The Editor's interface to the native code. This class has the same contract
    /// as the NativeMethods from the C++/CLI variant of AGS.Native.
    /// </summary>
    public class NativeMethods
    {
        // Keep the reference to prevent it from being garbage collected
        private static readonly NativeLibrary.MessageBoxCallback _messageBoxCallback = ShowMessageBox;

        internal static Encoding GameTextEncoding { get; private set; }
        internal static string EditorVersion { get; private set; }

        public NativeMethods(string editorVersion)
        {
            EditorVersion = editorVersion;
        }

        public void Initialize()
        {
            GameTextEncoding = Encoding.UTF8;
            NativeLibrary.AgsNative_SetMessageBoxCallback(_messageBoxCallback);
            if (!NativeLibrary.AgsNative_Initialize())
                throw new AGS.Types.InvalidDataException(NativeLibrary.GetError());
        }

        public void Shutdown()
        {
            NativeLibrary.AgsNative_Shutdown();
        }

        private static void ShowMessageBox(IntPtr text, IntPtr caption)
        {
            MessageBox.Show(NativeLibrary.PtrToString(text), NativeLibrary.PtrToString(caption),
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        #region Game settings

        public void NewWorkingDirSet(string workingDir)
        {
            NativeLibrary.Check(NativeLibrary.AgsNative_SetGameDir(workingDir));
        }

        public void NewGameLoaded(Game game, CompileMessages errors)
        {
            GameTextEncoding = game.TextEncoding;
            PaletteColoursUpdated(game);
            UpdateGame(game, true);
            UpdateSpritesToGame(game, errors);
        }

        public void SaveGame(Game game)
        {
            SaveSprites(game.Settings);
        }

        public void GameSettingsChanged(Game game)
        {
            GameTextEncoding = game.TextEncoding;
            UpdateGame(game, false);
        }

        public void PaletteColoursUpdated(Game game)
        {
            foreach (PaletteEntry entry in game.Palette)
                NativeLibrary.AgsNative_SetPaletteEntry(entry.Index, entry.Colour.R, entry.Colour.G, entry.Colour.B);
            NativeLibrary.AgsNative_PaletteUpdated();
        }

        private void UpdateGame(Game game, bool forceUpdate)
        {
            NativeWriter writer = new NativeWriter();
            writer.Write(game.UnicodeMode);
            writer.Write((int)game.Settings.ColorDepth);
            writer.Write(!game.Settings.UseLowResCoordinatesInScript);
            writer.Write(game.Settings.AllowRelativeAssetResolutions);
            writer.Write(game.Settings.LetterboxMode);
            writer.Write((int)game.Settings.LegacyLetterboxResolution);
            writer.Write(game.Settings.CustomResolution.Width);
            writer.Write(game.Settings.CustomResolution.Height);
            writer.Write(game.Settings.AntiAliasFonts);
            writer.Write(game.Settings.ClipGUIControls);
            writer.Write(game.TextEncoding.CodePage);
            for (int i = 0; i < 256; ++i)
                writer.Write(game.Palette[i].ColourType == PaletteColourType.Background);
            byte[] data = writer.ToArray();
            NativeLibrary.Check(NativeLibrary.AgsNative_UpdateGame(data, data.Length));

            NativeLibrary.AgsNative_SetFontCount(game.Fonts.Count);
            for (int i = 0; i < game.Fonts.Count; ++i)
                OnGameFontUpdated(game, i, forceUpdate);
        }

        #endregion

        #region Fonts

        public void OnGameFontAdded(Game game, int fontSlot)
        {
            NativeLibrary.AgsNative_SetFontCount(game.Fonts.Count);
            for (int i = fontSlot; i < game.Fonts.Count; ++i)
                OnGameFontUpdated(game, i, true);
        }

        public void OnGameFontDeleted(Game game, int fontSlot)
        {
            NativeLibrary.AgsNative_SetFontCount(game.Fonts.Count);
            NativeLibrary.AgsNative_FreeFont(fontSlot);
            for (int i = fontSlot; i < game.Fonts.Count; ++i)
                OnGameFontUpdated(game, i, true);
        }

        public void OnGameFontUpdated(Game game, int fontSlot, bool forceUpdate)
        {
            if (fontSlot < 0 || fontSlot >= game.Fonts.Count)
                return;

            AGS.Types.Font font = game.Fonts[fontSlot];
            int flags = 0;
            if (font.PointSize == 0)
                flags |= GetIntConstant("FFLG_SIZEMULTIPLIER");
            if (font.HeightDefinedBy == FontHeightDefinition.NominalHeight)
                flags |= GetIntConstant("FFLG_LOGICALNOMINALHEIGHT");
            else if (font.HeightDefinedBy == FontHeightDefinition.CustomValue)
                flags |= GetIntConstant("FFLG_LOGICALCUSTOMHEIGHT");
            if (font.TTFMetricsFixup == FontMetricsFixup.SetAscenderToHeight)
                flags |= GetIntConstant("FFLG_ASCENDERFIXUP");
            int outline = -1; // no outline
            if (font.OutlineStyle == FontOutlineStyle.Automatic)
                outline = GetIntConstant("FONT_OUTLINE_AUTO");
            else if (font.OutlineStyle == FontOutlineStyle.UseOutlineFont)
                outline = font.OutlineFont;

            NativeWriter writer = new NativeWriter();
            writer.Write(font.PointSize);
            writer.Write(font.SizeMultiplier);
            writer.Write(font.VerticalOffset);
            writer.Write(font.LineSpacing);
            writer.Write(font.CharacterSpacing);
            writer.Write(flags);
            writer.Write(outline);
            writer.Write((int)font.AutoOutlineStyle);
            writer.Write(font.AutoOutlineThickness);
            byte[] data = writer.ToArray();
            NativeLibrary.Check(NativeLibrary.AgsNative_UpdateFont(fontSlot, data, data.Length, forceUpdate));

            NativeReader reader = NativeLibrary.GetData();
            font.FamilyName = reader.ReadUTF8();
            font.Height = reader.ReadInt();
        }

        public void ReloadFont(int fontSlot)
        {
            if (!NativeLibrary.AgsNative_ReloadFont(fontSlot))
                throw new AGSEditorException(string.Format("Unable to load font {0}. {1}", fontSlot, NativeLibrary.GetError()));
        }

        public void ImportSCIFont(string fileName, int fontSlot)
        {
            NativeLibrary.Check(NativeLibrary.AgsNative_ImportSCIFont(fileName, fontSlot));
        }

        /// <summary>
        /// Measures the TTF font from the given file, and tries to find a point size corresponding
        /// to the closest pixel height match, returns the found point size.
        /// </summary>
        public int FindTTFSizeForHeight(string fileName, int size)
        {
            int height;
            if (!NativeLibrary.AgsNative_MeasureFontHeight(fileName, size, out height))
                throw new AGSEditorException(string.Format("Unable to load font {0}. Not a TTF font, or there an error occured while loading it.", fileName));
            return height;
        }

        public FontMetrics GetFontMetrics(int fontNum)
        {
            int lastChar, left, top, width, height;
            NativeLibrary.AgsNative_GetFontMetrics(fontNum, out lastChar, out left, out top, out width, out height);
            return new FontMetrics(0, lastChar, new Rectangle(left, top, width, height));
        }

        public int[] GetFontValidCharacters(int fontNum)
        {
            NativeLibrary.AgsNative_GetFontValidCharacters(fontNum);
            NativeReader reader = NativeLibrary.GetData();
            int[] codes = new int[reader.ReadInt()];
            for (int i = 0; i < codes.Length; ++i)
                codes[i] = reader.ReadInt();
            return codes;
        }

        // Draws font char sheet on the provided context
        public void DrawFont(IntPtr hDC, int fontNum, bool ansi_mode, bool only_valid_chars,
            int dc_atx, int dc_aty, int draw_atx, int draw_aty,
            int cell_w, int cell_h, int cell_space_x, int cell_space_y,
            int col_count, int row_count, int first_cell, float scaling)
        {
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawFont(dc, fontNum, ansi_mode, only_valid_chars,
                dc_atx, dc_aty, draw_atx, draw_aty, cell_w, cell_h, cell_space_x, cell_space_y,
                col_count, row_count, first_cell, scaling));
        }

        public void DrawTextUsingFont(IntPtr hDC, string text, int fontNum, bool right_to_left, bool draw_outline,
            int dc_atx, int dc_aty, int dc_width, int dc_height,
            int text_atx, int text_aty, int max_width, float scaling)
        {
            // native code does not understand '\r' so replace them here
            byte[] nativeText = GameTextEncoding.GetBytes(text.Replace("\r\n", "\n") + "\0");
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawText(dc, nativeText, fontNum, right_to_left, draw_outline,
                dc_atx, dc_aty, dc_width, dc_height, text_atx, text_aty, max_width, scaling));
        }

        #endregion

        #region Sprites

        public void DrawSprite(IntPtr hDC, int x, int y, int width, int height, int spriteNum, bool flipImage)
        {
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawSpriteStretch(dc, x, y, width, height, spriteNum, flipImage));
        }

        public void DrawSprite(IntPtr hDC, int x, int y, int spriteNum, bool flipImage)
        {
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawSprite(dc, x, y, spriteNum, flipImage));
        }

        public void DrawBlockOfColour(IntPtr hDC, int x, int y, int width, int height, int colourNum)
        {
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawBlockOfColour(dc, x, y, width, height, colourNum));
        }

        public void DrawViewLoop(IntPtr hDC, ViewLoop loopToDraw, int x, int y, int size, List<int> cursel)
        {
            int[] pics = loopToDraw.Frames.Select(f => f.Image).ToArray();
            byte[] flipped = loopToDraw.Frames.Select(f => (byte)(f.Flipped ? 1 : 0)).ToArray();
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawViewLoop(dc, pics, flipped, pics.Length,
                x, y, size, cursel.ToArray(), cursel.Count));
        }

        private static int ImportSprite(int slot, Bitmap bmp, int spriteImportMethod, int transColour, bool remapColours, bool useRoomBackgroundColours, bool alphaChannel)
        {
            NativeLibrary.WithBitmap(bmp, (ref NativeBitmapData data) => NativeLibrary.AgsNative_ImportSprite(ref slot, ref data,
                spriteImportMethod, transColour, remapColours, useRoomBackgroundColours, alphaChannel));
            return slot;
        }

        private static void LockColoursToRoom(Sprite sprite, bool useRoomBackgroundColours)
        {
            int roomNumber = NativeLibrary.AgsNative_GetLoadedRoomNumber();
            if ((sprite.ColorDepth == 8) && useRoomBackgroundColours && (roomNumber >= 0))
                sprite.ColoursLockedToRoom = roomNumber;
        }

        public Sprite AddSpriteFromBitmap(Bitmap bmp, int spriteImportMethod, int transColour, bool remapColours, bool useRoomBackgroundColours, bool alphaChannel)
        {
            int slot = ImportSprite(-1, bmp, spriteImportMethod, transColour, remapColours, useRoomBackgroundColours, alphaChannel);
            if (slot < 0)
                return null;
            Sprite sprite = new Sprite(slot, bmp.Width, bmp.Height, NativeLibrary.AgsNative_GetSpriteColorDepth(slot),
                SpriteImportResolution.Real, alphaChannel);
            LockColoursToRoom(sprite, useRoomBackgroundColours);
            return sprite;
        }

        public void ReplaceSpriteWithBitmap(Sprite spr, Bitmap bmp, int spriteImportMethod, int transColour, bool remapColours, bool useRoomBackgroundColours, bool alphaChannel)
        {
            ImportSprite(spr.Number, bmp, spriteImportMethod, transColour, remapColours, useRoomBackgroundColours, alphaChannel);
            spr.Resolution = SpriteImportResolution.Real;
            spr.ColorDepth = NativeLibrary.AgsNative_GetSpriteColorDepth(spr.Number);
            spr.Width = bmp.Width;
            spr.Height = bmp.Height;
            spr.AlphaChannel = alphaChannel;
            spr.ColoursLockedToRoom = null;
            LockColoursToRoom(spr, useRoomBackgroundColours);
        }

        public Bitmap GetSpriteBitmap(int spriteSlot)
        {
            return NativeLibrary.ReadBitmap(NativeLibrary.AgsNative_GetSpriteBitmap(spriteSlot));
        }

        public Bitmap GetSpriteBitmapAs32Bit(int spriteSlot, int width, int height)
        {
            return NativeLibrary.ReadBitmap(NativeLibrary.AgsNative_GetSpriteBitmap32(spriteSlot, width, height));
        }

        public void DeleteSprite(int spriteSlot)
        {
            NativeLibrary.AgsNative_DeleteSprite(spriteSlot);
        }

        private static SpriteImportResolution GetSpriteResolution(int flags)
        {
            if ((flags & GetIntConstant("SPF_VAR_RESOLUTION")) == 0)
                return SpriteImportResolution.Real;
            return (flags & GetIntConstant("SPF_HIRES")) != 0 ? SpriteImportResolution.HighRes : SpriteImportResolution.LowRes;
        }

        public AGS.Types.SpriteInfo GetSpriteInfo(int spriteSlot)
        {
            int width, height, flags;
            NativeLibrary.AgsNative_GetSpriteInfo(spriteSlot, out width, out height, out flags);
            return new AGS.Types.SpriteInfo(width, height, GetSpriteResolution(flags));
        }

        public int GetSpriteWidth(int spriteSlot)
        {
            return GetSpriteInfo(spriteSlot).Width;
        }

        public int GetSpriteHeight(int spriteSlot)
        {
            return GetSpriteInfo(spriteSlot).Height;
        }

        public Size GetMaxSpriteSize(int[] sprites, out bool hasLowResSprites)
        {
            int width = 0, height = 0;
            hasLowResSprites = false;
            foreach (int slot in sprites)
            {
                AGS.Types.SpriteInfo info = GetSpriteInfo(slot);
                width = Math.Max(width, info.Width);
                height = Math.Max(height, info.Height);
                hasLowResSprites |= info.Resolution == SpriteImportResolution.LowRes;
            }
            return new Size(width, height);
        }

        public bool CropSpriteEdges(IList<Sprite> sprites, bool symmetric)
        {
            int left, top, width, height;
            int[] slots = sprites.Select(s => s.Number).ToArray();
            bool result = NativeLibrary.AgsNative_CropSprites(slots, slots.Length, symmetric, out left, out top, out width, out height);

            int newWidth = GetSpriteWidth(sprites[0].Number);
            int newHeight = GetSpriteHeight(sprites[0].Number);
            if (newWidth == sprites[0].Width && newHeight == sprites[0].Height)
                return false; // no change

            foreach (Sprite sprite in sprites)
            {
                sprite.ImportAsTile = true;
                // Remember that this sprite may have been a tile already
                sprite.OffsetX += left;
                sprite.OffsetY += top;
                sprite.ImportWidth = width;
                sprite.ImportHeight = height;
                sprite.Width = newWidth;
                sprite.Height = newHeight;
            }
            return result;
        }

        private static bool IsValidSpriteNumber(int spriteNumber)
        {
            return (spriteNumber >= 0) && (spriteNumber < GetIntConstant("MAX_STATIC_SPRITES"));
        }

        public bool DoesSpriteExist(int spriteNumber)
        {
            return IsValidSpriteNumber(spriteNumber) && NativeLibrary.AgsNative_DoesSpriteExist(spriteNumber);
        }

        public int FindNearestFreeSpriteNumber(int spriteNumber, int[] replaceableNumbers)
        {
            if (!IsValidSpriteNumber(spriteNumber))
                return -1;
            return NativeLibrary.AgsNative_FindFreeSprite(spriteNumber, replaceableNumbers, replaceableNumbers.Length);
        }

        public void ChangeSpriteNumber(Sprite sprite, int newNumber)
        {
            if (!IsValidSpriteNumber(newNumber))
                throw new AGSEditorException("Invalid sprite number");
            NativeLibrary.AgsNative_ChangeSpriteNumber(sprite.Number, newNumber);
            sprite.Number = newNumber;
        }

        public void ChangeSpriteNumbers(Sprite[] sprites, int[] newNumbers)
        {
            int total = Math.Min(sprites.Length, newNumbers.Length);
            NativeLibrary.AgsNative_ChangeSpriteNumbers(sprites.Select(s => s.Number).ToArray(), newNumbers, total);
            for (int i = 0; i < total; ++i)
                sprites[i].Number = newNumbers[i];
        }

        public void SpriteResolutionsChanged(Sprite[] sprites)
        {
            foreach (Sprite sprite in sprites)
                NativeLibrary.AgsNative_UpdateSpriteResolution(sprite.Number,
                    sprite.Resolution != SpriteImportResolution.Real, sprite.Resolution == SpriteImportResolution.HighRes);
        }

        public Dictionary<int, Sprite> LoadAllSpriteDimensions()
        {
            Dictionary<int, Sprite> sprites = new Dictionary<int, Sprite>();
            int slotCount = NativeLibrary.AgsNative_GetSpriteSlotCount();
            for (int i = 0; i < slotCount; ++i)
            {
                int width, height, colorDepth, flags;
                if (!NativeLibrary.AgsNative_LoadSprite(i, out width, out height, out colorDepth))
                    continue;
                int infoWidth, infoHeight;
                NativeLibrary.AgsNative_GetSpriteInfo(i, out infoWidth, out infoHeight, out flags);
                sprites.Add(i, new Sprite(i, width, height, colorDepth, GetSpriteResolution(flags),
                    (flags & GetIntConstant("SPF_ALPHACHANNEL")) != 0));
            }
            return sprites;
        }

        public void LoadNewSpriteFile()
        {
            if (!NativeLibrary.AgsNative_ResetSpriteFile(null, null))
                throw new AGSEditorException("Unable to load spriteset from ACSPRSET.SPR.\n" + NativeLibrary.GetError());
        }

        public bool HaveSpritesBeenModified()
        {
            return NativeLibrary.AgsNative_GetSpritesModified();
        }

        private static void UpdateSprites(SpriteFolder folder, List<int> missing)
        {
            foreach (Sprite sprite in folder.Sprites)
            {
                int flags = 0;
                if (sprite.Resolution != SpriteImportResolution.Real)
                {
                    flags |= GetIntConstant("SPF_VAR_RESOLUTION");
                    if (sprite.Resolution == SpriteImportResolution.HighRes)
                        flags |= GetIntConstant("SPF_HIRES");
                }
                if (sprite.AlphaChannel)
                    flags |= GetIntConstant("SPF_ALPHACHANNEL");
                if (!NativeLibrary.AgsNative_RegisterSprite(sprite.Number, flags))
                    missing.Add(sprite.Number);
            }

            foreach (SpriteFolder subFolder in folder.SubFolders)
                UpdateSprites(subFolder, missing);
        }

        private static bool RemoveLeftoverSprites(SpriteFolder folder)
        {
            bool removed = false;
            int slotCount = NativeLibrary.AgsNative_GetSpriteSlotCount();
            // NOTE: we do not ever remove sprite 0, because it's used as a placeholder too
            for (int i = 1; i < slotCount; ++i)
            {
                if (NativeLibrary.AgsNative_DoesSpriteExist(i) && (folder.FindSpriteByID(i, true) == null))
                {
                    NativeLibrary.AgsNative_DeleteSprite(i);
                    removed = true;
                }
            }
            return removed;
        }

        private static void UpdateSpritesToGame(Game game, CompileMessages errors)
        {
            // Test for missing sprites: when the game has a sprite ref,
            // but the sprite file does not have respective data
            List<int> missing = new List<int>();
            UpdateSprites(game.RootSpriteFolder, missing);
            if (missing.Count > 0)
            {
                const int maxNums = 40;
                string sprnum = string.Join(", ", missing.Take(maxNums));
                if (missing.Count > maxNums)
                    sprnum += string.Format(", and {0} more.", missing.Count - maxNums);

                NativeLibrary.AgsNative_SetSpritesModified(true);
                errors.Add(new CompileWarning(string.Format(
                    "Sprite file (acsprset.spr) contained less sprites than the game project referenced ({0} sprites were missing). " +
                    "This could happen if it was not saved properly last time, or the files in your project folder got corrupted for some reason. " +
                    "Some sprites could be missing actual images.{1}{1}" +
                    "You may try restoring them by:{1}" +
                    "    a) reimporting individual sprites from the source files,{1}" +
                    "    b) File -> Restore all sprites from sources,{1}" +
                    "    c) using sprite backup file \"backup_acsprset.spr\".{1}{1}" +
                    "Affected sprites:{1}{2}",
                    missing.Count, Environment.NewLine, sprnum)));
            }

            // Test for leftovers: when the game does NOT have a sprite ref,
            // but the sprite file has the data in the slot.
            if (RemoveLeftoverSprites(game.RootSpriteFolder))
            {
                NativeLibrary.AgsNative_SetSpritesModified(true);
                errors.Add(new CompileWarning(
                    "Sprite file (acsprset.spr) contained extra data that is not referenced by the game project. " +
                    "This could happen if it was not saved properly last time. This leftover data will be removed completely " +
                    "next time you save your project. This should not affect your game."));
            }
        }

        private static void SaveSprites(Settings gameSettings)
        {
            int storeFlags = gameSettings.OptimizeSpriteStorage ? (int)SpriteFile.StorageFlags.OptimizeForSize : 0;
            int compress = (int)gameSettings.CompressSpritesType;
            if (!NativeLibrary.AgsNative_GetSpritesModified() &&
                (compress == NativeLibrary.AgsNative_GetSpriteCompression()) &&
                (storeFlags == NativeLibrary.AgsNative_GetSpriteStoreFlags()))
                return;

            string tempSpriteFile, tempIndexFile;
            try
            {
                tempSpriteFile = Path.GetTempFileName();
                tempIndexFile = Path.GetTempFileName();
            }
            catch (Exception e)
            {
                throw new AGSEditorException("Unable to create a temporary file to save sprites to.", e);
            }

            bool indexSaved;
            if (!NativeLibrary.AgsNative_SaveSprites(tempSpriteFile, tempIndexFile, storeFlags, compress, out indexSaved))
                throw new AGSEditorException(string.Format("Unable to save the sprites. An error occurred whilst writing the sprite file:{0}{1}{0}Temp path: {2}",
                    Environment.NewLine, NativeLibrary.GetError(), tempSpriteFile));
            ReplaceSpriteFile(tempSpriteFile, indexSaved ? tempIndexFile : null, true);
        }

        public void ReplaceSpriteFile(string srcFileName, string srcIndexFileName)
        {
            ReplaceSpriteFile(srcFileName, srcIndexFileName, false);
        }

        private const string SPRITE_FILE_NAME = "acsprset.spr";
        private const string SPRITE_INDEX_FILE_NAME = "sprindex.dat";

        // Updates the backup and spritefile, moving it from the temp location.
        private static void PutNewSpriteFileIntoProject(string tempSpriteFile, string tempIndexFile)
        {
            NativeLibrary.AgsNative_DetachSpriteFile();
            // Now when sprites are safe, move last sprite file to backup file
            string backupName = "backup_" + SPRITE_FILE_NAME;
            try
            {
                File.Delete(backupName);
                if (File.Exists(SPRITE_FILE_NAME))
                    File.Move(SPRITE_FILE_NAME, backupName);
            }
            catch (Exception)
            {// TODO: ignore for now, but proper warning output system in needed here
            }

            // And then temp file to its final location
            try
            {
                File.Delete(SPRITE_FILE_NAME);
                File.Move(tempSpriteFile, SPRITE_FILE_NAME);
            }
            catch (Exception e)
            {
                throw new AGSEditorException("Unable to replace the previous sprite file in your project folder.", e);
            }

            // Sprite index is wanted but optional, so react to exceptions separately
            try
            {
                File.Delete(SPRITE_INDEX_FILE_NAME);
                if (!string.IsNullOrEmpty(tempIndexFile))
                    File.Move(tempIndexFile, SPRITE_INDEX_FILE_NAME);
            }
            catch (Exception)
            {// TODO: ignore for now, but proper warning output system in needed here
            }
        }

        private static void ReplaceSpriteFile(string newSpriteFile, string newIndexFile, bool fallbackToTempFiles)
        {
            string useSpriteFile = SPRITE_FILE_NAME;
            string useIndexFile = SPRITE_INDEX_FILE_NAME;
            Exception mainException = null;
            try
            {
                PutNewSpriteFileIntoProject(newSpriteFile, newIndexFile);
            }
            catch (Exception e)
            {
                mainException = e;
                if (fallbackToTempFiles)
                {
                    useSpriteFile = newSpriteFile;
                    useIndexFile = newIndexFile ?? string.Empty;
                }
            }

            // Reset the sprite cache to whichever file was successfully saved
            if (!NativeLibrary.AgsNative_ResetSpriteFile(useSpriteFile, useIndexFile))
                throw new AGSEditorException(string.Format("Unable to re-initialize sprite file after save.{0}{1}",
                    Environment.NewLine, NativeLibrary.GetError()), mainException);
            if (mainException != null)
            {
                if (fallbackToTempFiles)
                    throw new AGSEditorException(string.Format("Unable to save sprites in your project folder. The sprites were saved to a temporary location:{0}{1}",
                        Environment.NewLine, useSpriteFile), mainException);
                throw new AGSEditorException("Unable to save sprites in your project folder.", mainException);
            }
            NativeLibrary.AgsNative_SetSpritesModified(false);
        }

        #endregion

        #region GUI

        public void DrawGUI(IntPtr hDC, int x, int y, GUI gui, int resolutionFactor, float scale, int controlTransparency, int selectedControl)
        {
            byte[] data = GUIWriter.Write(gui);
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawGUI(dc, x, y, data, data.Length,
                resolutionFactor, scale, controlTransparency, selectedControl));
        }

        #endregion

        #region Rooms

        private static Room LoadRoom(UnloadedRoom roomToLoad, Encoding defEncoding, bool forEditing)
        {
            IntPtr handle = NativeLibrary.AgsNative_LoadRoom(roomToLoad.FileName, roomToLoad.Number, forEditing);
            NativeLibrary.Check(handle != IntPtr.Zero);
            Room room = new Room(roomToLoad.Number);
            RoomConverter.Read(NativeLibrary.GetData(), room, defEncoding);
            room._roomStructPtr = handle;
            room.Description = roomToLoad.Description;
            room.Script = roomToLoad.Script;
            return room;
        }

        public Room LoadRoomForEditing(UnloadedRoom roomToLoad, Encoding defEncoding)
        {
            return LoadRoom(roomToLoad, defEncoding, true);
        }

        public Room LoadRoom(UnloadedRoom roomToLoad, Encoding defEncoding)
        {
            return LoadRoom(roomToLoad, defEncoding, false);
        }

        public void UnloadRoom(Room room)
        {
            if (room._roomStructPtr != IntPtr.Zero)
                NativeLibrary.AgsNative_FreeRoom(room._roomStructPtr);
            room._roomStructPtr = IntPtr.Zero;
        }

        private static void SaveRoom(Room room, IntPtr handle)
        {
            byte[] data = RoomConverter.Write(room);
            CompiledScript script = room.Script == null ? null : room.Script.CompiledData as CompiledScript;
            NativeLibrary.Check(NativeLibrary.AgsNative_SaveRoom(handle, room.FileName, data, data.Length,
                script == null ? IntPtr.Zero : script.Handle, room.BackgroundCount));
        }

        public void SaveRoomFile(Room roomToSave)
        {
            SaveRoom(roomToSave, roomToSave._roomStructPtr);
        }

        public void SaveDefaultRoomFile(Room roomToSave)
        {
            SaveRoom(roomToSave, IntPtr.Zero);
        }

        public string LoadRoomScript(string roomFileName)
        {
            bool hasScript;
            NativeLibrary.Check(NativeLibrary.AgsNative_LoadRoomScript(roomFileName, out hasScript));
            return hasScript ? NativeLibrary.GetData().ReadString(Utilities.AnsiEncoding) : null;
        }

        public void DrawRoomBackground(IntPtr hDC, Room room, int x, int y, int backgroundNumber, float scaleFactor, RoomAreaMaskType maskType, int selectedArea, int maskTransparency)
        {
            NativeLibrary.Paint(hDC, (dc) => NativeLibrary.AgsNative_DrawRoomBackground(dc, room._roomStructPtr, x, y, backgroundNumber,
                scaleFactor, (int)maskType, selectedArea, maskTransparency));
        }

        private static void UpdateBackgroundInfo(Room room, bool updateColorDepth)
        {
            int count, colorDepth;
            NativeLibrary.AgsNative_GetBackgroundInfo(room._roomStructPtr, out count, out colorDepth);
            room.BackgroundCount = count;
            if (updateColorDepth)
                room.ColorDepth = colorDepth;
        }

        public void ImportBackground(Room room, int backgroundNumber, Bitmap bmp, bool useExactPalette, bool sharePalette)
        {
            NativeLibrary.WithBitmap(bmp, (ref NativeBitmapData data) => NativeLibrary.AgsNative_ImportBackground(room._roomStructPtr,
                backgroundNumber, ref data, useExactPalette, sharePalette, room.Width, room.Height, (int)room.Resolution, room.MaskResolution));
            UpdateBackgroundInfo(room, true);
        }

        public void DeleteBackground(Room room, int backgroundNumber)
        {
            NativeLibrary.AgsNative_DeleteBackground(room._roomStructPtr, backgroundNumber);
            UpdateBackgroundInfo(room, false);
        }

        public Bitmap GetRoomBackgroundForPreview(Room room, int backgroundNumber)
        {
            return NativeLibrary.ReadBitmap(NativeLibrary.AgsNative_GetBackground32(room._roomStructPtr, backgroundNumber, room.Width, room.Height));
        }

        public Bitmap ExportRoomBackground(Room room, int backgroundNumber)
        {
            return NativeLibrary.ReadBitmap(NativeLibrary.AgsNative_GetBackground(room._roomStructPtr, backgroundNumber));
        }

        public void AdjustRoomResolution(Room room)
        {
            NativeLibrary.AgsNative_AdjustRoomResolution(room._roomStructPtr);
        }

        public void AdjustRoomMaskResolution(Room room)
        {
            NativeLibrary.AgsNative_AdjustRoomMasks(room._roomStructPtr, room.MaskResolution);
        }

        public void DrawLineOntoMask(Room room, RoomAreaMaskType maskType, int x1, int y1, int x2, int y2, int color)
        {
            NativeLibrary.AgsNative_DrawLineOntoMask(room._roomStructPtr, (int)maskType, x1, y1, x2, y2, color);
        }

        public void DrawFilledRectOntoMask(Room room, RoomAreaMaskType maskType, int x1, int y1, int x2, int y2, int color)
        {
            NativeLibrary.AgsNative_DrawRectOntoMask(room._roomStructPtr, (int)maskType, x1, y1, x2, y2, color);
        }

        public void DrawFillOntoMask(Room room, RoomAreaMaskType maskType, int x1, int y1, int color)
        {
            NativeLibrary.AgsNative_DrawFillOntoMask(room._roomStructPtr, (int)maskType, x1, y1, color);
        }

        public int GetAreaMaskPixel(Room room, RoomAreaMaskType maskType, int x, int y)
        {
            return NativeLibrary.AgsNative_GetMaskPixel(room._roomStructPtr, (int)maskType, x, y);
        }

        public void ImportAreaMask(Room room, RoomAreaMaskType maskType, Bitmap bmp)
        {
            NativeLibrary.WithBitmap(bmp, (ref NativeBitmapData data) =>
                NativeLibrary.AgsNative_ImportMask(room._roomStructPtr, (int)maskType, ref data));
        }

        public Bitmap ExportAreaMask(Room room, RoomAreaMaskType maskType)
        {
            return NativeLibrary.ReadBitmap(NativeLibrary.AgsNative_ExportMask(room._roomStructPtr, (int)maskType));
        }

        public void CreateUndoBuffer(Room room, RoomAreaMaskType maskType)
        {
            NativeLibrary.AgsNative_CreateUndoBuffer(room._roomStructPtr, (int)maskType);
        }

        public bool DoesUndoBufferExist()
        {
            return NativeLibrary.AgsNative_DoesUndoBufferExist();
        }

        public void ClearUndoBuffer()
        {
            NativeLibrary.AgsNative_ClearUndoBuffer();
        }

        public void RestoreFromUndoBuffer(Room room, RoomAreaMaskType maskType)
        {
            NativeLibrary.AgsNative_RestoreFromUndoBuffer(room._roomStructPtr, (int)maskType);
        }

        public void SetGreyedOutMasksEnabled(bool enabled)
        {
            NativeLibrary.AgsNative_SetGreyedOutMasksEnabled(enabled);
        }

        public void CreateBuffer(int width, int height)
        {
            NativeLibrary.AgsNative_CreateBuffer(width, height);
        }

        public void DrawSpriteToBuffer(int sprNum, int x, int y, float scale)
        {
            NativeLibrary.Check(NativeLibrary.AgsNative_DrawSpriteToBuffer(sprNum, x, y, scale));
        }

        public void RenderBufferToHDC(IntPtr hDC)
        {
            NativeLibrary.Paint(hDC, NativeLibrary.AgsNative_RenderBuffer);
        }

        #endregion

        #region Import of games and templates

        public Game ImportOldGameFile(string fileName)
        {
            NativeLibrary.Check(NativeLibrary.AgsNative_ImportGame(fileName));
            return GameImporter.Read(NativeLibrary.GetData());
        }

        private static bool LoadTemplate(string fileName, bool isRoomTemplate, out string description, out Icon icon)
        {
            description = null;
            icon = null;
            if (!NativeLibrary.AgsNative_LoadTemplateFile(fileName, isRoomTemplate))
                return false;

            NativeReader reader = NativeLibrary.GetData();
            // Bring linebreaks in description to the uniform "\r\n" format.
            description = Regex.Replace(reader.ReadUTF8(), "(?<!\r)\n", "\r\n");
            byte[] iconData = reader.ReadBytes();
            if (iconData.Length > 0)
            {
                try
                {
                    icon = new Icon(new MemoryStream(iconData));
                }
                catch (Exception)
                {
                    // it is not a valid .ICO file, ignore it
                }
            }
            return true;
        }

        public GameTemplate LoadTemplateFile(string fileName)
        {
            string description;
            Icon icon;
            return LoadTemplate(fileName, false, out description, out icon) ? new GameTemplate(fileName, description, icon) : null;
        }

        public RoomTemplate LoadRoomTemplateFile(string fileName)
        {
            string description;
            Icon icon;
            return LoadTemplate(fileName, true, out description, out icon) ? new RoomTemplate(fileName, icon) : null;
        }

        public void ExtractTemplateFiles(string templateFileName)
        {
            if (!NativeLibrary.AgsNative_ExtractTemplateFiles(templateFileName))
                throw new AGSEditorException("Unable to extract template files.\n" + NativeLibrary.GetError());
        }

        public void ExtractRoomTemplateFiles(string templateFileName, int newRoomNumber)
        {
            if (!NativeLibrary.AgsNative_ExtractRoomTemplateFiles(templateFileName, newRoomNumber))
                throw new AGSEditorException("Unable to extract template files.\n" + NativeLibrary.GetError());
        }

        #endregion

        #region Miscellaneous

        // Returns a list of IScriptCompiler implementations embedded in AGS.Native
        public List<IScriptCompiler> GetEmbeddedScriptCompilers()
        {
            return new List<IScriptCompiler>() { new AGS3ScriptCompiler() };
        }

        public void UpdateFileIcon(string fileToUpdate, string iconFileName)
        {
            PEResources.ReplaceIcon(fileToUpdate, iconFileName);
        }

        public void UpdateFileVersionInfo(string fileToUpdate, byte[] authorNameUnicode, byte[] gameNameUnicode)
        {
            PEResources.ReplaceVersionInfo(fileToUpdate, authorNameUnicode, gameNameUnicode);
        }

        internal static int GetIntConstant(string name)
        {
            int value;
            if (!NativeLibrary.AgsNative_GetIntConstant(name, out value))
                throw new ArgumentException("Unknown native constant: " + name);
            return value;
        }

        /// <summary>
        /// Allows the Editor to reuse constants from the native code. Returns only System.Int32,
        /// System.String or a byte array, or null if there's no such constant.
        /// </summary>
        public object GetNativeConstant(string name)
        {
            if (name == null)
                return null;
            int value;
            if (NativeLibrary.AgsNative_GetIntConstant(name, out value))
            {
                // This one has the high bit set
                if (name == "GUIMAGIC")
                    return (uint)value;
                return value;
            }
            string text = NativeLibrary.GetStringConstant(name);
            if (name == "PASSWORD_ENC_STRING")
                return Encoding.ASCII.GetBytes(text);
            return text;
        }

        public void ReadIniFile(string fileName, Dictionary<string, Dictionary<string, string>> sections)
        {
            if (!NativeLibrary.AgsNative_ReadIniFile(fileName))
                return;

            sections.Clear();
            NativeReader reader = NativeLibrary.GetData();
            for (int sectionCount = reader.ReadInt(); sectionCount > 0; --sectionCount)
            {
                string sectionName = reader.ReadAscii();
                Dictionary<string, string> section = new Dictionary<string, string>();
                for (int itemCount = reader.ReadInt(); itemCount > 0; --itemCount)
                {
                    string key = reader.ReadAscii();
                    section[key] = reader.ReadUTF8();
                }
                sections[sectionName] = section;
            }
        }

        public void WriteIniFile(string fileName, Dictionary<string, Dictionary<string, string>> sections, bool mergeExisting)
        {
            NativeWriter writer = new NativeWriter();
            writer.Write(sections.Count);
            foreach (var section in sections)
            {
                writer.WriteAscii(section.Key);
                writer.Write(section.Value.Count);
                foreach (var item in section.Value)
                {
                    writer.WriteAscii(item.Key);
                    writer.Write(item.Value, Encoding.UTF8);
                }
            }
            byte[] data = writer.ToArray();
            NativeLibrary.Check(NativeLibrary.AgsNative_WriteIniFile(fileName, data, data.Length, mergeExisting));
        }

        #endregion
    }
}
