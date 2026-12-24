using AGS.Types;
using System;

namespace AGS.Native
{
    /// <summary>
    /// Writes GUI contents for painting them with the native code;
    /// see ReadGUI and ReadControl in agsnative_mono.cpp
    /// </summary>
    internal static class GUIWriter
    {
        public static byte[] Write(GUI gui)
        {
            NativeWriter writer = new NativeWriter();
            NormalGUI normalGui = gui as NormalGUI;
            writer.Write(normalGui != null);
            if (normalGui != null)
            {
                writer.Write(normalGui.Left);
                writer.Write(normalGui.Top);
                writer.Write(normalGui.Width);
                writer.Write(normalGui.Height);
                writer.Write(normalGui.Clickable);
                writer.Write(normalGui.Visible);
                writer.Write(normalGui.PopupYPos);
                writer.Write((int)normalGui.PopupStyle);
                writer.Write(normalGui.ZOrder);
                writer.Write(normalGui.BorderColor);
                writer.Write(normalGui.Transparency);
            }
            else
            {
                TextWindowGUI twGui = (TextWindowGUI)gui;
                writer.Write(twGui.EditorWidth);
                writer.Write(twGui.EditorHeight);
                writer.Write(twGui.Padding);
                writer.Write(twGui.TextColor);
            }
            writer.Write(gui.BackgroundColor);
            writer.Write(gui.BackgroundImage);

            writer.Write(gui.Controls.Count);
            foreach (GUIControl control in gui.Controls)
                WriteControl(writer, control);
            return writer.ToArray();
        }

        private static void WriteType(NativeWriter writer, string constantName)
        {
            writer.Write(NativeMethods.GetIntConstant(constantName));
        }

        private static void WriteControl(NativeWriter writer, GUIControl control)
        {
            GUIButton button = control as GUIButton;
            GUILabel label = control as GUILabel;
            GUITextBox textbox = control as GUITextBox;
            GUIListBox listbox = control as GUIListBox;
            GUISlider slider = control as GUISlider;
            GUIInventory invwindow = control as GUIInventory;
            GUITextWindowEdge edge = control as GUITextWindowEdge;
            if (button != null)
            {
                WriteType(writer, "GOBJ_BUTTON");
                writer.Write(button.Image);
                writer.Write(true);
                writer.Write(button.BorderShadeColor);
                writer.Write(button.TextColor);
                writer.Write(button.TextOutlineColor);
                writer.Write(button.MouseOverBackgroundColor);
                writer.Write(button.PushedBackgroundColor);
                writer.Write(button.MouseOverBorderColor);
                writer.Write(button.PushedBorderColor);
                writer.Write(button.MouseOverTextColor);
                writer.Write(button.PushedTextColor);
                writer.Write(button.ColorStyle == ButtonColorStyle.Dynamic || button.ColorStyle == ButtonColorStyle.DynamicFlat);
                writer.Write(button.ColorStyle == ButtonColorStyle.DynamicFlat);
                writer.Write(button.Font);
                writer.Write(button.MouseoverImage);
                writer.Write(button.PushedImage);
                writer.Write((int)button.TextAlignment);
                writer.Write(button.WrapText);
                writer.Write(button.ClipImage);
                writer.WriteTextProperty(button.Text);
            }
            else if (label != null)
            {
                WriteType(writer, "GOBJ_LABEL");
                writer.Write(label.TextColor);
                writer.Write(label.TextOutlineColor);
                writer.Write(label.Font);
                writer.Write((int)label.TextAlignment);
                writer.WriteTextProperty(label.Text);
            }
            else if (textbox != null)
            {
                WriteType(writer, "GOBJ_TEXTBOX");
                writer.Write(textbox.TextColor);
                writer.Write(textbox.TextOutlineColor);
                writer.Write(textbox.Font);
                writer.Write((int)textbox.TextAlignment);
            }
            else if (listbox != null)
            {
                WriteType(writer, "GOBJ_LISTBOX");
                writer.Write(listbox.TextColor);
                writer.Write(listbox.TextOutlineColor);
                writer.Write(listbox.Font);
                writer.Write(listbox.SelectedTextColor);
                writer.Write(listbox.SelectedBackgroundColor);
                writer.Write((int)listbox.TextAlignment);
                writer.Write(listbox.Translated);
                writer.Write(listbox.ShowScrollArrows);
            }
            else if (slider != null)
            {
                WriteType(writer, "GOBJ_SLIDER");
                writer.Write(slider.MinValue);
                writer.Write(slider.MaxValue);
                writer.Write(slider.Value);
                writer.Write(slider.HandleImage);
                writer.Write(slider.HandleOffset);
                writer.Write(slider.HandleColor);
                writer.Write(slider.BorderShadeColor);
                writer.Write(slider.BackgroundImage);
            }
            else if (invwindow != null)
            {
                WriteType(writer, "GOBJ_INVENTORY");
                writer.Write(invwindow.CharacterID);
                writer.Write(invwindow.ItemWidth);
                writer.Write(invwindow.ItemHeight);
            }
            else if (edge != null)
            {
                WriteType(writer, "GOBJ_BUTTON");
                writer.Write(edge.Image);
                writer.Write(false);
            }
            else
            {
                throw new AGSEditorException("Unknown control type found: " + control.GetType().Name);
            }

            writer.Write(control.Left);
            writer.Write(control.Top);
            writer.Write(control.Width);
            writer.Write(control.Height);
            writer.Write(control.ID);
            writer.Write(control.ZOrder);
            writer.Write(control.SolidBackground);
            writer.Write(control.ShowBorder);
            writer.Write(control.BackgroundColor);
            writer.Write(control.BorderColor);
            writer.Write(control.BorderWidth);
            writer.Write(control.PaddingX);
            writer.Write(control.PaddingY);
        }
    }
}
