using AGS.Types;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace AGS.Native
{
    /// <summary>
    /// Exchanges room's contents with the native code;
    /// see WriteRoom and ReadRoom in agsnative_mono.cpp
    /// </summary>
    internal static class RoomConverter
    {
        #region From native

        public static void ReadProperties(NativeReader reader, CustomProperties properties, Encoding encoding)
        {
            for (int count = reader.ReadInt(); count > 0; --count)
            {
                CustomProperty newProp = new CustomProperty();
                newProp.Name = reader.ReadAscii(); // property name is always ASCII
                newProp.Value = reader.ReadString(encoding);
                properties.PropertyValues.Add(newProp.Name, newProp);
            }
        }

        public static void Read(NativeReader reader, Room room, Encoding defEncoding)
        {
            // Account for room encoding (could be imported from another game)
            Encoding encoding = defEncoding ?? NativeMethods.GameTextEncoding;
            int codepage = reader.ReadInt();
            if (codepage >= 0)
            {
                try
                {
                    encoding = Encoding.GetEncoding(codepage);
                }
                catch (Exception) { /* keep the default one */ }
            }

            string roomScriptName = string.Format("room{0}.asc", room.Number);

            room.GameID = reader.ReadInt();
            room.BottomEdgeY = reader.ReadInt();
            room.LeftEdgeX = reader.ReadInt();
            room.MusicVolumeAdjustment = (RoomVolumeAdjustment)reader.ReadInt();
            room.PlayerCharacterView = reader.ReadInt();
            room.PlayMusicOnRoomLoad = reader.ReadInt();
            room.RightEdgeX = reader.ReadInt();
            room.SaveLoadEnabled = reader.ReadBool();
            room.ShowPlayerCharacter = reader.ReadBool();
            room.TopEdgeY = reader.ReadInt();
            room.Width = reader.ReadInt();
            room.Height = reader.ReadInt();
            room.ColorDepth = reader.ReadInt();
            room.BackgroundAnimationDelay = reader.ReadInt();
            room.BackgroundAnimationEnabled = reader.ReadBool();
            room.BackgroundCount = reader.ReadInt();
            room.Resolution = (RoomResolution)reader.ReadInt();
            room.MaskResolution = reader.ReadInt();

            for (int count = reader.ReadInt(); count > 0; --count)
            {
                string name = reader.ReadAscii();
                room.OldInteractionVariables.Add(new OldInteractionVariable(name, reader.ReadInt()));
            }

            int messageCount = reader.ReadInt();
            for (int i = 0; i < messageCount; ++i)
            {
                RoomMessage message = new RoomMessage(i);
                message.Text = reader.ReadString(encoding);
                int displayAs = reader.ReadInt();
                message.ShowAsSpeech = displayAs > 0;
                message.CharacterID = displayAs - 1;
                message.DisplayNextMessageAfter = reader.ReadBool();
                message.AutoRemoveAfterTime = reader.ReadBool();
                room.Messages.Add(message);
            }

            int objectCount = reader.ReadInt();
            for (int i = 0; i < objectCount; ++i)
            {
                RoomObject obj = new RoomObject(room);
                obj.ID = i;
                obj.Image = reader.ReadInt();
                obj.Transparency = reader.ReadInt();
                obj.StartX = reader.ReadInt();
                obj.StartY = reader.ReadInt();
                obj.Visible = reader.ReadBool();
                obj.Clickable = reader.ReadBool();
                obj.Baseline = reader.ReadInt();
                obj.Solid = reader.ReadBool();
                int x = reader.ReadInt();
                int y = reader.ReadInt();
                int width = reader.ReadInt();
                int height = reader.ReadInt();
                obj.BlockingRectangle = new Rectangle(x, y, width, height);
                obj.Name = reader.ReadAscii();
                obj.Description = reader.ReadString(encoding);
                obj.UseRoomAreaScaling = reader.ReadBool();
                obj.UseRoomAreaLighting = reader.ReadBool();
                ReadProperties(reader, obj.Properties, encoding);
                InteractionConverter.Read(reader, obj.Interactions, string.Format("object{0}_", i), null, 2);
                obj.Interactions.ScriptModule = roomScriptName;
                room.Objects.Add(obj);
            }

            int hotspotCount = reader.ReadInt();
            for (int i = 0; i < hotspotCount; ++i)
            {
                RoomHotspot hotspot = room.Hotspots[i];
                hotspot.ID = i;
                hotspot.Description = reader.ReadString(encoding);
                hotspot.Name = reader.ReadAscii();
                int x = reader.ReadInt();
                hotspot.WalkToPoint = new Point(x, reader.ReadInt());
                ReadProperties(reader, hotspot.Properties, encoding);
                InteractionConverter.Read(reader, hotspot.Interactions, string.Format("hotspot{0}_", i), null, 1);
                hotspot.Interactions.ScriptModule = roomScriptName;
            }

            int areaCount = reader.ReadInt();
            for (int i = 0; i < areaCount; ++i)
            {
                RoomWalkableArea area = room.WalkableAreas[i];
                area.ID = i;
                area.AreaSpecificView = reader.ReadInt();
                area.UseContinuousScaling = reader.ReadBool();
                int scalingFar = reader.ReadInt();
                int scalingNear = reader.ReadInt();
                area.ScalingLevel = scalingFar;
                area.MinScalingLevel = scalingFar;
                area.MaxScalingLevel = area.UseContinuousScaling ? scalingNear : area.MinScalingLevel;
            }

            int walkBehindCount = reader.ReadInt();
            for (int i = 0; i < walkBehindCount; ++i)
            {
                room.WalkBehinds[i].ID = i;
                room.WalkBehinds[i].Baseline = reader.ReadInt();
            }

            int regionCount = reader.ReadInt();
            for (int i = 0; i < regionCount; ++i)
            {
                RoomRegion area = room.Regions[i];
                area.ID = i;
                // NOTE: Region's light level value exposed in editor is always 100 units higher,
                // for compatibility with older versions of the editor.
                area.LightLevel = reader.ReadInt();
                area.UseColourTint = reader.ReadBool();
                int tint = reader.ReadInt();
                int luminance = reader.ReadInt();
                area.BlueTint = (tint >> 16) & 0xFF;
                area.GreenTint = (tint >> 8) & 0xFF;
                area.RedTint = tint & 0xFF;
                // Set saturation's and luminance's default values in the editor if it is disabled in room data
                int saturation = (tint >> 24) & 0xFF;
                area.TintSaturation = (saturation > 0 && area.UseColourTint) ? saturation :
                    Utilities.GetDefaultValue(area.GetType(), "TintSaturation", 0);
                area.TintLuminance = area.UseColourTint ? luminance :
                    Utilities.GetDefaultValue(area.GetType(), "TintLuminance", 0);
                InteractionConverter.Read(reader, area.Interactions, string.Format("region{0}_", i), null, 0);
                area.Interactions.ScriptModule = roomScriptName;
            }

            ReadProperties(reader, room.Properties, encoding);
            InteractionConverter.Read(reader, room.Interactions, "room_", null, 0);
            room.Interactions.ScriptModule = roomScriptName;
        }

        #endregion

        #region To native

        private static void WriteProperties(NativeWriter writer, CustomProperties properties)
        {
            writer.Write(properties.PropertyValues.Count);
            foreach (CustomProperty prop in properties.PropertyValues.Values)
            {
                writer.WriteAscii(prop.Name); // property name is ASCII
                writer.WriteTextProperty(prop.Value);
            }
        }

        private static void WriteInteractions(NativeWriter writer, Interactions interactions)
        {
            writer.WriteAscii(interactions.ScriptModule);
            writer.Write(interactions.ScriptFunctionNames.Length);
            foreach (string funcName in interactions.ScriptFunctionNames)
                writer.WriteAscii(funcName);
        }

        public static byte[] Write(Room room)
        {
            NativeWriter writer = new NativeWriter();
            writer.Write((int)room.Resolution);
            writer.Write(room.MaskResolution);
            writer.Write(room.GameID);
            writer.Write(room.BottomEdgeY);
            writer.Write(room.LeftEdgeX);
            writer.Write((int)room.MusicVolumeAdjustment);
            writer.Write(room.PlayerCharacterView);
            writer.Write(room.RightEdgeX);
            writer.Write(room.ShowPlayerCharacter);
            writer.Write(room.TopEdgeY);
            writer.Write(room.Width);
            writer.Write(room.Height);
            writer.Write(room.BackgroundAnimationDelay);
            writer.Write(room.BackgroundAnimationEnabled);

            writer.Write(room.Messages.Count);
            foreach (RoomMessage message in room.Messages)
            {
                writer.WriteTextProperty(message.Text);
                writer.Write(message.ShowAsSpeech ? message.CharacterID + 1 : 0);
                writer.Write(message.DisplayNextMessageAfter);
                writer.Write(message.AutoRemoveAfterTime);
            }

            writer.Write(room.Objects.Count);
            foreach (RoomObject obj in room.Objects)
            {
                writer.WriteAscii(obj.Name);
                writer.Write(obj.Image);
                writer.Write(obj.Transparency);
                writer.Write(obj.StartX);
                writer.Write(obj.StartY);
                writer.Write(obj.Visible);
                writer.Write(obj.Baseline);
                writer.WriteTextProperty(obj.Description);
                writer.Write(obj.UseRoomAreaScaling);
                writer.Write(obj.UseRoomAreaLighting);
                writer.Write(obj.Clickable);
                writer.Write(obj.Solid);
                writer.Write(obj.BlockingRectangle.Left);
                writer.Write(obj.BlockingRectangle.Top);
                writer.Write(obj.BlockingRectangle.Width);
                writer.Write(obj.BlockingRectangle.Height);
                WriteProperties(writer, obj.Properties);
                WriteInteractions(writer, obj.Interactions);
            }

            writer.Write(room.Hotspots.Count);
            foreach (RoomHotspot hotspot in room.Hotspots)
            {
                writer.WriteTextProperty(hotspot.Description);
                writer.WriteAscii(hotspot.Name);
                writer.Write(hotspot.WalkToPoint.X);
                writer.Write(hotspot.WalkToPoint.Y);
                WriteProperties(writer, hotspot.Properties);
                WriteInteractions(writer, hotspot.Interactions);
            }

            writer.Write(room.WalkableAreas.Count);
            foreach (RoomWalkableArea area in room.WalkableAreas)
            {
                writer.Write(area.AreaSpecificView);
                writer.Write(area.UseContinuousScaling);
                writer.Write(area.UseContinuousScaling ? area.MinScalingLevel : area.ScalingLevel);
                writer.Write(area.MaxScalingLevel);
            }

            writer.Write(room.WalkBehinds.Count);
            foreach (RoomWalkBehind area in room.WalkBehinds)
                writer.Write(area.Baseline);

            writer.Write(room.Regions.Count);
            foreach (RoomRegion area in room.Regions)
            {
                if (area.UseColourTint)
                {
                    writer.Write(area.RedTint | (area.GreenTint << 8) | (area.BlueTint << 16) | (area.TintSaturation << 24));
                    writer.Write((area.TintLuminance * 25) / 10);
                }
                else
                {
                    writer.Write(0);
                    // NOTE: Region's light level value exposed in editor is always 100 units higher,
                    // for compatibility with older versions of the editor.
                    writer.Write(area.LightLevel - 100);
                }
                WriteInteractions(writer, area.Interactions);
            }

            WriteProperties(writer, room.Properties);
            WriteInteractions(writer, room.Interactions);

            // Encoding hint
            writer.Write(NativeMethods.GameTextEncoding.CodePage);
            return writer.ToArray();
        }

        #endregion
    }
}
