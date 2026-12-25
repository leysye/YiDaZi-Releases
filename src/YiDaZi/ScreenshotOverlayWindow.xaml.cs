using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace YiDaZi;

public partial class ScreenshotOverlayWindow : Window
{
    private System.Windows.Point? _startPoint;
    private Rect _selection;

    public ScreenshotOverlayWindow()
    {
        InitializeComponent();
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        Loaded += (_, _) => Activate();
    }

    public Bitmap? CapturedImage { get; private set; }

    private void RootGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _startPoint = e.GetPosition(RootGrid);
        _selection = new Rect(_startPoint.Value, _startPoint.Value);
        UpdateSelectionVisual();
        RootGrid.CaptureMouse();
    }

    private void RootGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (_startPoint is null || e.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        _selection = new Rect(_startPoint.Value, e.GetPosition(RootGrid));
        UpdateSelectionVisual();
    }

    private async void RootGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_startPoint is null)
        {
            return;
        }

        RootGrid.ReleaseMouseCapture();
        _selection = new Rect(_startPoint.Value, e.GetPosition(RootGrid));
        _startPoint = null;

        if (_selection.Width < 12 || _selection.Height < 12)
        {
            DialogResult = false;
            Close();
            return;
        }

        try
        {
            var topLeft = PointToScreen(new System.Windows.Point(_selection.Left, _selection.Top));
            var bottomRight = PointToScreen(new System.Windows.Point(_selection.Right, _selection.Bottom));
            var left = (int)Math.Round(Math.Min(topLeft.X, bottomRight.X));
            var top = (int)Math.Round(Math.Min(topLeft.Y, bottomRight.Y));
            var width = Math.Max(1, (int)Math.Round(Math.Abs(bottomRight.X - topLeft.X)));
            var height = Math.Max(1, (int)Math.Round(Math.Abs(bottomRight.Y - topLeft.Y)));

            Opacity = 0;
            await Task.Delay(120);

            var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.CopyFromScreen(left, top, 0, 0, new System.Drawing.Size(width, height));
            }

            CapturedImage = bitmap;
            DialogResult = true;
        }
        catch (Exception)
        {
            DialogResult = false;
        }
        finally
        {
            Close();
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            Close();
        }
    }

    private void UpdateSelectionVisual()
    {
        Canvas.SetLeft(SelectionFill, _selection.Left);
        Canvas.SetTop(SelectionFill, _selection.Top);
        SelectionFill.Width = _selection.Width;
        SelectionFill.Height = _selection.Height;

        Canvas.SetLeft(SelectionBorder, _selection.Left);
        Canvas.SetTop(SelectionBorder, _selection.Top);
        SelectionBorder.Width = _selection.Width;
        SelectionBorder.Height = _selection.Height;

        SelectionFill.Visibility = Visibility.Visible;
        SelectionBorder.Visibility = Visibility.Visible;
        HintPanel.Visibility = Visibility.Collapsed;
    }
}
