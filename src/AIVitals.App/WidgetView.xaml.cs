using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace AIVitals.App;

public partial class WidgetView : System.Windows.Controls.UserControl
{
    public WidgetView() => InitializeComponent();

    internal Border SurfaceBorder => CardBorder;
    internal TranslateTransform SlideTransformElement => SlideTransform;
    internal DropShadowEffect CardShadowEffect => CardShadow;
    internal UIElement LeftPeekIndicator => LeftPeekHandle;
    internal UIElement RightPeekIndicator => RightPeekHandle;
}
