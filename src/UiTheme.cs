using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace BinItOrKeepIt
{
    /// <summary>
    /// Single source of truth for BinIt or KeepIt's unified dark theme tokens, styles, and vector icons.
    /// </summary>
    internal static class UiTheme
    {
        public static readonly FontFamily PrimaryFont = new FontFamily("Segoe UI");

        // Core dark surfaces (shared globally across Home, Sort, Review, Complete, Modals, Tooltips)
        public static readonly SolidColorBrush BgCanvas = FreezeBrush("#1E1E1E");
        public static readonly SolidColorBrush SurfaceChrome = FreezeBrush("#252525");
        public static readonly SolidColorBrush SurfaceCard = FreezeBrush("#282828");
        public static readonly SolidColorBrush SurfaceInset = FreezeBrush("#222222");
        public static readonly SolidColorBrush SurfaceElevated = FreezeBrush("#313131");
        public static readonly SolidColorBrush SurfaceHover = FreezeBrush("#3D3D3D");
        public static readonly SolidColorBrush SurfacePressed = FreezeBrush("#484848");

        // Borders & dividers
        public static readonly SolidColorBrush BorderSubtle = FreezeBrush("#383838");
        public static readonly SolidColorBrush BorderStrong = FreezeBrush("#4D4D4D");

        // Text hierarchy
        public static readonly SolidColorBrush TextPrimary = FreezeBrush("#F5F3EF");
        public static readonly SolidColorBrush TextSecondary = FreezeBrush("#B5B2AA");
        public static readonly SolidColorBrush TextMuted = FreezeBrush("#8E8B84");

        // Action colors
        public static readonly SolidColorBrush BinRed = FreezeBrush("#C94A4A");
        public static readonly SolidColorBrush BinRedHover = FreezeBrush("#B03E3E");
        public static readonly SolidColorBrush BinRedPressed = FreezeBrush("#963333");

        public static readonly SolidColorBrush KeepGreen = FreezeBrush("#3A8C5C");
        public static readonly SolidColorBrush KeepGreenHover = FreezeBrush("#2F754C");
        public static readonly SolidColorBrush KeepGreenPressed = FreezeBrush("#26603E");

        public static readonly SolidColorBrush NeutralBlue = FreezeBrush("#3B6B8C");
        public static readonly SolidColorBrush NeutralBlueHover = FreezeBrush("#315A77");
        public static readonly SolidColorBrush NeutralBluePressed = FreezeBrush("#274961");

        // Dark semantic status pills & banners
        public static readonly SolidColorBrush KeptPillBg = FreezeBrush("#214732");
        public static readonly SolidColorBrush KeptPillText = FreezeBrush("#9EE2B8");
        public static readonly SolidColorBrush BinPillBg = FreezeBrush("#542424");
        public static readonly SolidColorBrush BinPillText = FreezeBrush("#F7ACAC");

        public static readonly SolidColorBrush AccentBlueBg = FreezeBrush("#1E2E3B");
        public static readonly SolidColorBrush AccentBlueBorder = FreezeBrush("#375973");
        public static readonly SolidColorBrush AccentBlueText = FreezeBrush("#A8D4F5");

        public static readonly SolidColorBrush AccentGreenBg = FreezeBrush("#1C3426");
        public static readonly SolidColorBrush AccentGreenBorder = FreezeBrush("#3A8C5C");

        public static readonly SolidColorBrush AccentRedBg = FreezeBrush("#362020");
        public static readonly SolidColorBrush AccentRedBorder = FreezeBrush("#7D3A3A");

        public static readonly SolidColorBrush AccentAmberBg = FreezeBrush("#3D2E16");
        public static readonly SolidColorBrush AccentAmberBorder = FreezeBrush("#B88435");
        public static readonly SolidColorBrush AccentAmberText = FreezeBrush("#F7CE7E");

        public static readonly SolidColorBrush ScrimDark = FreezeBrush("#B3121212");
        public static readonly SolidColorBrush FloatingPillBg = FreezeBrush("#D9181818");
        public static readonly SolidColorBrush KeptVeilBg = FreezeBrush("#66235939");

        public static SolidColorBrush FreezeBrush(string hex)
        {
            Color color = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public static DropShadowEffect CreateCardShadow()
        {
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.Opacity = 0.35;
            shadow.BlurRadius = 26;
            shadow.ShadowDepth = 6;
            shadow.Direction = 270;
            shadow.Freeze();
            return shadow;
        }

        public static DropShadowEffect CreateSubtleShadow()
        {
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.Color = Colors.Black;
            shadow.Opacity = 0.25;
            shadow.BlurRadius = 14;
            shadow.ShadowDepth = 3;
            shadow.Direction = 270;
            shadow.Freeze();
            return shadow;
        }

        /// <summary>
        /// Registers global dark styles for ToolTip, ScrollBar, and CheckBox so no browser/OS light chrome appears anywhere.
        /// </summary>
        public static void ApplyGlobalDarkStyles(ResourceDictionary resources)
        {
            if (resources == null) return;

            resources[typeof(ToolTip)] = BuildDarkToolTipStyle();
            resources[typeof(ScrollBar)] = BuildDarkScrollBarStyle();
            resources[typeof(CheckBox)] = BuildDarkCheckBoxStyle();
        }

        private static Style BuildDarkToolTipStyle()
        {
            Style style = new Style(typeof(ToolTip));
            style.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceElevated));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextPrimary));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, BorderStrong));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, PrimaryFont));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 13.5));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 8, 12, 8)));

            ControlTemplate tpl = new ControlTemplate(typeof(ToolTip));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            border.AppendChild(presenter);
            tpl.VisualTree = border;

            style.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            return style;
        }

        private static Style BuildDarkScrollBarStyle()
        {
            const string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>" +
                "  <Setter Property='Background' Value='#1E1E1E'/>" +
                "  <Setter Property='Width' Value='12'/>" +
                "  <Setter Property='MinWidth' Value='12'/>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='ScrollBar'>" +
                "        <Grid Background='#1E1E1E' SnapsToDevicePixels='True'>" +
                "          <Track x:Name='PART_Track' IsDirectionReversed='True'>" +
                "            <Track.DecreaseRepeatButton>" +
                "              <RepeatButton Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/>" +
                "            </Track.DecreaseRepeatButton>" +
                "            <Track.Thumb>" +
                "              <Thumb>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='Thumb'>" +
                "                    <Border x:Name='ThumbRect' Background='#484848' CornerRadius='4' Margin='2'/>" +
                "                    <ControlTemplate.Triggers>" +
                "                      <Trigger Property='IsMouseOver' Value='True'>" +
                "                        <Setter TargetName='ThumbRect' Property='Background' Value='#636363'/>" +
                "                      </Trigger>" +
                "                      <Trigger Property='IsDragging' Value='True'>" +
                "                        <Setter TargetName='ThumbRect' Property='Background' Value='#787878'/>" +
                "                      </Trigger>" +
                "                    </ControlTemplate.Triggers>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "            <Track.IncreaseRepeatButton>" +
                "              <RepeatButton Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/>" +
                "            </Track.IncreaseRepeatButton>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";

            return (Style)System.Windows.Markup.XamlReader.Parse(xaml);
        }

        private static Style BuildDarkCheckBoxStyle()
        {
            Style style = new Style(typeof(CheckBox));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextSecondary));
            style.Setters.Add(new Setter(Control.FontFamilyProperty, PrimaryFont));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));

            ControlTemplate tpl = new ControlTemplate(typeof(CheckBox));
            FrameworkElementFactory sp = new FrameworkElementFactory(typeof(StackPanel));
            sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            sp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory box = new FrameworkElementFactory(typeof(Border));
            box.Name = "CheckBoxBorder";
            box.SetValue(FrameworkElement.WidthProperty, 20.0);
            box.SetValue(FrameworkElement.HeightProperty, 20.0);
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            box.SetValue(Border.BackgroundProperty, SurfaceElevated);
            box.SetValue(Border.BorderBrushProperty, BorderStrong);
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1.5));
            box.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory checkPath = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            checkPath.Name = "CheckMark";
            checkPath.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M3.5,8.5 L7,12 L13.5,4.5"));
            checkPath.SetValue(System.Windows.Shapes.Shape.StrokeProperty, Brushes.White);
            checkPath.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 2.2);
            checkPath.SetValue(System.Windows.Shapes.Shape.StrokeStartLineCapProperty, PenLineCap.Round);
            checkPath.SetValue(System.Windows.Shapes.Shape.StrokeEndLineCapProperty, PenLineCap.Round);
            checkPath.SetValue(System.Windows.Shapes.Shape.StrokeLineJoinProperty, PenLineJoin.Round);
            checkPath.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            box.AppendChild(checkPath);

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            sp.AppendChild(box);
            sp.AppendChild(presenter);
            tpl.VisualTree = sp;

            Trigger checkedTrig = new Trigger();
            checkedTrig.Property = ToggleButton.IsCheckedProperty;
            checkedTrig.Value = true;
            checkedTrig.Setters.Add(new Setter(Border.BackgroundProperty, NeutralBlue, "CheckBoxBorder"));
            checkedTrig.Setters.Add(new Setter(Border.BorderBrushProperty, NeutralBlue, "CheckBoxBorder"));
            checkedTrig.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "CheckMark"));
            tpl.Triggers.Add(checkedTrig);

            Trigger hoverTrig = new Trigger();
            hoverTrig.Property = UIElement.IsMouseOverProperty;
            hoverTrig.Value = true;
            hoverTrig.Setters.Add(new Setter(Border.BorderBrushProperty, TextSecondary, "CheckBoxBorder"));
            tpl.Triggers.Add(hoverTrig);

            style.Setters.Add(new Setter(Control.TemplateProperty, tpl));
            return style;
        }

        public static ImageSource LoadEmbeddedAppIcon()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("BinItOrKeepIt.app.ico"))
                {
                    if (s != null)
                    {
                        BitmapDecoder decoder = BitmapDecoder.Create(
                            s,
                            BitmapCreateOptions.PreservePixelFormat,
                            BitmapCacheOption.OnLoad);

                        BitmapFrame best = null;
                        for (int i = 0; i < decoder.Frames.Count; i++)
                        {
                            BitmapFrame frame = decoder.Frames[i];
                            if (best == null || frame.PixelWidth > best.PixelWidth)
                            {
                                best = frame;
                            }
                        }

                        if (best != null)
                        {
                            if (best.CanFreeze && !best.IsFrozen) best.Freeze();
                            return best;
                        }
                    }
                }
            }
            catch
            {
                // Ignore if icon resource missing
            }
            return null;
        }

        public static Button CreateStyledButton(
            string label,
            UIElement icon,
            SolidColorBrush bg,
            SolidColorBrush hoverBg,
            SolidColorBrush pressedBg,
            SolidColorBrush fg,
            SolidColorBrush borderBrush,
            double fontSize,
            FontWeight fontWeight,
            double cornerRadius,
            Thickness padding)
        {
            Button btn = new Button();
            btn.FontFamily = PrimaryFont;
            btn.FontSize = fontSize;
            btn.FontWeight = fontWeight;
            btn.Foreground = fg;
            btn.Background = bg;
            btn.BorderBrush = borderBrush ?? Brushes.Transparent;
            btn.BorderThickness = borderBrush != null ? new Thickness(1.25) : new Thickness(0);
            btn.Padding = padding;
            btn.Cursor = Cursors.Hand;
            btn.Focusable = false;
            btn.SnapsToDevicePixels = true;

            if (icon != null)
            {
                StackPanel sp = new StackPanel();
                sp.Orientation = Orientation.Horizontal;
                sp.VerticalAlignment = VerticalAlignment.Center;
                sp.HorizontalAlignment = HorizontalAlignment.Center;

                FrameworkElement fe = icon as FrameworkElement;
                if (fe != null)
                {
                    fe.VerticalAlignment = VerticalAlignment.Center;
                    fe.Margin = new Thickness(0, 0, 9, 0);
                }
                sp.Children.Add(icon);

                TextBlock tb = new TextBlock();
                tb.Text = label;
                tb.VerticalAlignment = VerticalAlignment.Center;
                sp.Children.Add(tb);

                btn.Content = sp;
            }
            else
            {
                btn.Content = label;
            }

            ControlTemplate tpl = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "BtnBorder";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);

            tpl.VisualTree = border;

            Trigger hoverTrigger = new Trigger();
            hoverTrigger.Property = UIElement.IsMouseOverProperty;
            hoverTrigger.Value = true;
            hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "BtnBorder"));
            tpl.Triggers.Add(hoverTrigger);

            Trigger pressedTrigger = new Trigger();
            pressedTrigger.Property = Button.IsPressedProperty;
            pressedTrigger.Value = true;
            pressedTrigger.Setters.Add(new Setter(Border.BackgroundProperty, pressedBg, "BtnBorder"));
            tpl.Triggers.Add(pressedTrigger);

            Trigger disabledTrigger = new Trigger();
            disabledTrigger.Property = UIElement.IsEnabledProperty;
            disabledTrigger.Value = false;
            disabledTrigger.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4, "BtnBorder"));
            tpl.Triggers.Add(disabledTrigger);

            btn.Template = tpl;
            return btn;
        }

        public static void SetButtonLabel(Button btn, string newLabel)
        {
            StackPanel sp = btn.Content as StackPanel;
            if (sp != null && sp.Children.Count > 1)
            {
                TextBlock tb = sp.Children[1] as TextBlock;
                if (tb != null)
                {
                    tb.Text = newLabel;
                    return;
                }
            }
            btn.Content = newLabel;
        }

        public static UIElement CreateVectorIcon(string pathData, Brush strokeOrFill, double size, bool isStroke, double strokeThickness)
        {
            Viewbox vb = new Viewbox();
            vb.Width = size;
            vb.Height = size;
            vb.Stretch = Stretch.Uniform;

            Canvas c = new Canvas();
            c.Width = 24;
            c.Height = 24;

            System.Windows.Shapes.Path p = new System.Windows.Shapes.Path();
            p.Data = Geometry.Parse(pathData);
            if (isStroke)
            {
                p.Stroke = strokeOrFill;
                p.StrokeThickness = strokeThickness;
                p.StrokeStartLineCap = PenLineCap.Round;
                p.StrokeEndLineCap = PenLineCap.Round;
                p.StrokeLineJoin = PenLineJoin.Round;
                p.Fill = Brushes.Transparent;
            }
            else
            {
                p.Fill = strokeOrFill;
            }

            c.Children.Add(p);
            vb.Child = c;
            return vb;
        }

        public static UIElement CreateTrashIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M3,6 L21,6 M8,6 L8,4 C8,3.4 8.4,3 9,3 L15,3 C15.6,3 16,3.4 16,4 L16,6 M6,6 L7.2,19.5 C7.3,20.4 8,21 8.9,21 L15.1,21 C16,21 16.7,20.4 16.8,19.5 L18,6 M10,11 L10,16.5 M14,11 L14,16.5",
                color, size, true, 2.0);
        }

        public static UIElement CreateCheckIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M4.5,12.5 L9.8,17.8 L19.8,6.8",
                color, size, true, 2.6);
        }

        public static UIElement CreateFolderIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M3,7 C3,5.9 3.9,5 5,5 L9.2,5 L11.2,7.5 L19,7.5 C20.1,7.5 21,8.4 21,9.5 L21,17.5 C21,18.6 20.1,19.5 19,19.5 L5,19.5 C3.9,19.5 3,18.6 3,17.5 Z",
                color, size, true, 2.0);
        }

        public static UIElement CreateUndoIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M9,14 L4,9 L9,4 M4,9 L14.5,9 C17.8,9 20,11.2 20,14.2 C20,17.2 17.8,19.5 14.5,19.5 L11,19.5",
                color, size, true, 2.1);
        }

        public static UIElement CreateReviewIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M4,5 L10,5 L10,11 L4,11 Z M14,5 L20,5 L20,11 L14,11 Z M4,14 L10,14 L10,20 L4,20 Z M14,14 L20,14 L20,20 L14,20 Z",
                color, size, true, 1.9);
        }

        public static UIElement CreatePlayArrowIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M5,12 L19,12 M13,6 L19,12 L13,18",
                color, size, true, 2.3);
        }

        public static UIElement CreateBrokenPhotoIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M4,5 C4,4.4 4.4,4 5,4 L19,4 C19.6,4 20,4.4 20,5 L20,19 C20,19.6 19.6,20 19,20 L5,20 C4.4,20 4,19.6 4,19 Z M8.5,10 A1.5,1.5 0 1 1 8.5,7 A1.5,1.5 0 1 1 8.5,10 M4.5,17 L9.5,12.5 L13,15.5 L15.5,13 L19.5,17",
                color, size, true, 1.8);
        }

        public static UIElement CreateExternalLinkIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M14,4 L20,4 L20,10 M20,4 L10,14 M17,13 L17,19 C17,19.6 16.6,20 16,20 L5,20 C4.4,20 4,19.6 4,19 L4,8 C4,7.4 4.4,7 5,7 L11,7",
                color, size, true, 2.0);
        }

        public static UIElement CreateWarningTriangleIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M12,3.5 L21,19.5 L3,19.5 Z M12,9.5 L12,14 M12,17 L12,17.2",
                color, size, true, 2.1);
        }

        public static UIElement CreatePlusIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M12,5 L12,19 M5,12 L19,12",
                color, size, true, 2.3);
        }

        public static UIElement CreateCloseIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M6,6 L18,18 M18,6 L6,18",
                color, size, true, 2.2);
        }

        public static UIElement CreateFolderMoveIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M3,7 C3,5.9 3.9,5 5,5 L9.2,5 L11.2,7.5 L19,7.5 C20.1,7.5 21,8.4 21,9.5 L21,17.5 C21,18.6 20.1,19.5 19,19.5 L5,19.5 C3.9,19.5 3,18.6 3,17.5 Z M10,13.5 L15.5,13.5 M13,11 L15.5,13.5 L13,16",
                color, size, true, 1.9);
        }

        public static UIElement CreateDownloadIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M12,4 L12,15 M7.5,10.5 L12,15 L16.5,10.5 M5,19 L19,19",
                color, size, true, 2.1);
        }

        public static UIElement CreateUpdateCheckIcon(Brush color, double size)
        {
            return CreateVectorIcon(
                "M20,12 A8,8 0 1 1 17.6,6.3 M20,4 L20,8.5 L15.5,8.5",
                color, size, true, 2.0);
        }

        public static string Plural(int count, string singular, string plural)
        {
            return count == 1
                ? string.Format("1 {0}", singular)
                : string.Format("{0} {1}", count, plural);
        }
    }
}
