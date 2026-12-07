using System;
using System.Windows;
using System.Windows.Forms.Integration;
using System.Windows.Media;

namespace PainelAtalhos
{
    internal sealed class EmojiTextBox : ElementHost
    {
        readonly Func<string> getText;
        readonly Action<string> setText;

        public EmojiTextBox(bool readOnly)
        {
            FrameworkElement inner;
            if (readOnly)
            {
                var block = new Emoji.Wpf.TextBlock {
                    FontSize = 13,
                    Foreground = Brush(Theme.Text),
                    Background = System.Windows.Media.Brushes.Transparent,
                    TextWrapping = TextWrapping.Wrap,
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
                    VerticalAlignment = System.Windows.VerticalAlignment.Top
                };
                inner = block;
                getText = () => block.Text;
                setText = value => block.Text = value;
            }
            else
            {
                BackColor = Theme.Field;
                var editor = new Emoji.Wpf.RichTextBox {
                    IsReadOnly = false,
                    FontSize = 13,
                    Foreground = Brush(Theme.Text),
                    Background = Brush(Theme.Field),
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(3, 4, 3, 4),
                    VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Hidden,
                    HorizontalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Disabled
                };
                inner = editor;
                getText = () => editor.Text;
                setText = value => editor.Text = value;
            }
            Child = inner;
        }

        public override string Text
        {
            get { return getText(); }
            set { setText(value ?? ""); }
        }

        static SolidColorBrush Brush(System.Drawing.Color color)
        {
            return new SolidColorBrush(System.Windows.Media.Color.FromRgb(color.R, color.G, color.B));
        }
    }
}
