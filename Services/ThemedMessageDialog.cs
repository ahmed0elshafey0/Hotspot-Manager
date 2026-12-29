using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using Color = System.Windows.Media.Color;
using ColorConverter = System.Windows.Media.ColorConverter;
using Control = System.Windows.Controls.Control;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;

namespace HotspotManager.Services;

/// <summary>Application-styled replacement for native MessageBox alerts.</summary>
public sealed class ThemedMessageDialog : Window
{
    private const string Page = "PageBrush";
    private const string Panel = "PanelBrush";
    private const string BorderColor = "EdgeBrush";
    private const string Text = "TextBrush";
    private const string Muted = "MutedBrush";

    private MessageBoxResult _result;

    private ThemedMessageDialog(string message, string caption, MessageBoxButton buttons,
        MessageBoxImage image, MessageBoxResult defaultResult)
    {
        FlowDirection = UiLanguage.Current.Direction;
        message = UiLanguage.Display(message);
        caption = UiLanguage.Display(caption);
        Title = caption;
        Width = 540;
        MinWidth = 480;
        MaxWidth = 680;
        SizeToContent = SizeToContent.Height;
        MinHeight = 215;
        MaxHeight = 520;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        Background = Brush(Page);
        Foreground = Brush(Text);
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 13;
        WindowStyle = WindowStyle.SingleBorderWindow;
        _result = DefaultFor(buttons, defaultResult);

        if (System.Windows.Application.Current?.MainWindow?.Icon is { } appIcon)
            Icon = appIcon;

        SourceInitialized += (_, _) => WindowTitleBarTheme.Apply(this);
        Content = BuildContent(message, caption, buttons, image, defaultResult);
    }

    public static MessageBoxResult Show(string message, string caption, MessageBoxButton buttons,
        MessageBoxImage image, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        var dialog = new ThemedMessageDialog(message, caption, buttons, image, defaultResult);
        var owner = GetOwner();
        if (owner != null && owner != dialog)
        {
            dialog.Owner = owner;
            dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        _ = dialog.ShowDialog();
        return dialog._result;
    }

    private static Window? GetOwner()
    {
        try
        {
            var windows = System.Windows.Application.Current?.Windows;
            if (windows == null) return null;
            foreach (Window window in windows)
                if (window.IsActive && window.IsVisible) return window;
            var main = System.Windows.Application.Current?.MainWindow;
            return main is { IsVisible: true } ? main : null;
        }
        catch { return null; }
    }

    private UIElement BuildContent(string message, string caption, MessageBoxButton buttons,
        MessageBoxImage image, MessageBoxResult defaultResult)
    {
        var root = new Grid { Margin = new Thickness(22, 20, 22, 18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var heading = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 17) };
        var accent = AccentFor(image);
        var iconCircle = new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(ThemeService.Redwood ? 6 : 21),
            Background = Brush(accent.Background),
            BorderBrush = Brush(accent.Foreground),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = accent.Glyph,
                Foreground = Brush(accent.Foreground),
                FontSize = 22,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            }
        };
        heading.Children.Add(iconCircle);
        var headingText = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(13, 0, 0, 0) };
        headingText.Children.Add(new TextBlock
        {
            Text = caption,
            Foreground = Brush(Text),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        });
        headingText.Children.Add(new TextBlock
        {
            Text = UiLanguage.Display(image == MessageBoxImage.Warning || image == MessageBoxImage.Exclamation
                ? "Please review before continuing"
                : image == MessageBoxImage.Error || image == MessageBoxImage.Hand || image == MessageBoxImage.Stop
                    ? "The operation needs attention"
                    : "RoutePilot"),
            Foreground = Brush(Muted),
            FontSize = 11,
            Margin = new Thickness(0, 3, 0, 0)
        });
        heading.Children.Add(headingText);
        Grid.SetRow(heading, 0);
        root.Children.Add(heading);

        var messageBorder = new Border
        {
            Background = Brush(Panel),
            BorderBrush = Brush(BorderColor),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(ThemeService.Redwood ? 4 : 8),
            Padding = new Thickness(15, 13, 15, 13),
            Margin = new Thickness(0, 0, 0, 20),
            Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = 250,
                Content = new TextBlock
                {
                    Text = message,
                    Foreground = Brush("BodyBrush"),
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20,
                    MaxWidth = 610
                }
            }
        };
        Grid.SetRow(messageBorder, 1);
        root.Children.Add(messageBorder);

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var buttonSpecs = GetButtons(buttons);
        foreach (var spec in buttonSpecs)
        {
            var isPrimary = spec.Result is MessageBoxResult.Yes or MessageBoxResult.OK;
            var button = CreateButton(spec.Text, isPrimary, spec.Result == defaultResult);
            button.Margin = new Thickness(8, 0, 0, 0);
            button.IsDefault = spec.Result == defaultResult;
            button.IsCancel = spec.Result == MessageBoxResult.Cancel ||
                (buttons == MessageBoxButton.YesNo && spec.Result == MessageBoxResult.No);
            button.Click += (_, _) =>
            {
                _result = spec.Result;
                DialogResult = true;
            };
            buttonPanel.Children.Add(button);
        }
        Grid.SetRow(buttonPanel, 2);
        root.Children.Add(buttonPanel);

        Closed += (_, _) => { /* A title-bar close keeps the preselected safe default. */ };
        return root;
    }

    private static Button CreateButton(string text, bool primary, bool isDefault)
    {
        var background = primary ? "AccentBrush" : "RaisedBrush";
        var hover = primary ? "AccentBrush" : "EdgeBrush";
        var b = new Button
        {
            Content = UiLanguage.Display(text),
            MinWidth = 94,
            Height = 37,
            Padding = new Thickness(17, 7, 17, 7),
            Foreground = primary ? Brush("OnFillBrush") : Brush(Text),
            Background = Brush(background),
            BorderBrush = Brush(primary ? "FocusBrush" : "StrongEdgeBrush"),
            BorderThickness = new Thickness(1),
            FontWeight = isDefault ? FontWeights.SemiBold : FontWeights.Normal,
            FocusVisualStyle = null,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        var template = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "surface");
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        presenter.SetValue(ContentPresenter.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
        border.AppendChild(presenter);
        template.VisualTree = border;
        var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hoverTrigger.Setters.Add(new Setter(Border.BackgroundProperty, Brush(hover), "surface"));
        template.Triggers.Add(hoverTrigger);
        var pressedTrigger = new Trigger { Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, Value = true };
        pressedTrigger.Setters.Add(new Setter(Border.OpacityProperty, 0.86, "surface"));
        template.Triggers.Add(pressedTrigger);
        b.Template = template;
        return b;
    }

    private static (string Text, MessageBoxResult Result)[] GetButtons(MessageBoxButton buttons) => buttons switch
    {
        MessageBoxButton.OK => new[] { ("OK", MessageBoxResult.OK) },
        MessageBoxButton.OKCancel => new[] { ("Cancel", MessageBoxResult.Cancel), ("OK", MessageBoxResult.OK) },
        MessageBoxButton.YesNo => new[] { ("Yes", MessageBoxResult.Yes), ("No", MessageBoxResult.No) },
        MessageBoxButton.YesNoCancel => new[] { ("Yes", MessageBoxResult.Yes), ("No", MessageBoxResult.No), ("Cancel", MessageBoxResult.Cancel) },
        _ => new[] { ("OK", MessageBoxResult.OK) }
    };

    private static MessageBoxResult DefaultFor(MessageBoxButton buttons, MessageBoxResult result)
    {
        if (result != MessageBoxResult.None) return result;
        return buttons switch
        {
            MessageBoxButton.YesNo or MessageBoxButton.YesNoCancel => MessageBoxResult.No,
            MessageBoxButton.OKCancel => MessageBoxResult.Cancel,
            _ => MessageBoxResult.OK
        };
    }

    private static (string Glyph, string Foreground, string Background) AccentFor(MessageBoxImage image)
    {
        if (image == MessageBoxImage.Error || image == MessageBoxImage.Hand || image == MessageBoxImage.Stop)
            return ("×", "DangerBrush", "ErrorSurfaceBrush");
        if (image == MessageBoxImage.Warning || image == MessageBoxImage.Exclamation)
            return ("!", "WarningBrush", "WarningSurfaceBrush");
        if (image == MessageBoxImage.Question)
            return ("?", "LinkBrush", "SelectedBrush");
        return ("i", "LinkBrush", "SelectedBrush");
    }

    private static SolidColorBrush Brush(string key) => ThemeService.Brush(key);
}
