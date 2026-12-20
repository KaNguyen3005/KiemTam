using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KiemTam.App.ViewModels;

namespace KiemTam.App.Views.Pages;

public partial class TodayView : UserControl
{
    private bool _isCompactLayout;

    public TodayView()
    {
        InitializeComponent();
        UpdateHeroArtAndTextBounds();
    }

    public void FocusQuickAdd()
    {
        QuickAddTextBox.Focus();
        QuickAddTextBox.SelectAll();
    }

    public void SetSideStatsContent(object content)
    {
        StatsSidePresenter.Content = content;
    }

    public void ApplyResponsiveLayout(bool isCompact, double availableWidthDip = 0)
    {
        _isCompactLayout = isCompact;

        if (isCompact)
        {
            ClockDisplayText.FontSize = 48;
            ClockDisplayText.LineHeight = 52;
            EmptyHeroTitleText.FontSize = 30;
            HeroContentPanel.Margin = new Thickness(24, 20, 24, 20);
            HeroShadeLayer.Background = (Brush)FindResource("KT.ShadeCompact");

            LeftColDef.Width = new GridLength(1, GridUnitType.Star);
            SpacerColDef.Width = new GridLength(0);
            RightColDef.Width = new GridLength(0);

            Grid.SetColumn(StatsSidePresenter, 0);
            Grid.SetRow(StatsSidePresenter, 1);
            StatsSidePresenter.Margin = new Thickness(0, 16, 0, 0);
        }
        else
        {
            ClockDisplayText.FontSize = 72;
            ClockDisplayText.LineHeight = 76;
            EmptyHeroTitleText.FontSize = 38;
            HeroContentPanel.Margin = new Thickness(40, 28, 32, 28);
            HeroShadeLayer.Background = (Brush)FindResource("KT.Shade");

            LeftColDef.Width = new GridLength(3, GridUnitType.Star);
            SpacerColDef.Width = new GridLength(16);
            RightColDef.Width = new GridLength(2, GridUnitType.Star);

            Grid.SetColumn(StatsSidePresenter, 2);
            Grid.SetRow(StatsSidePresenter, 0);
            StatsSidePresenter.Margin = new Thickness(0);
        }

        UpdateHeroArtAndTextBounds(availableWidthDip);
    }

    public void PlayStartGlow(bool reduceMotion)
    {
        HeroStartGlowBorder.BeginAnimation(OpacityProperty, null);
        if (reduceMotion)
        {
            HeroStartGlowBorder.Opacity = 0;
            return;
        }

        // FR-24: Bắt đầu làm sáng viền nhẹ một lần rồi đứng yên
        var anim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(450)
        };
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.85, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(450))));
        HeroStartGlowBorder.BeginAnimation(OpacityProperty, anim);
    }

    public void PlayCompleteSweep(bool reduceMotion)
    {
        HeroCompleteSweepRect.BeginAnimation(OpacityProperty, null);
        HeroSweepTransform.BeginAnimation(TranslateTransform.XProperty, null);

        if (reduceMotion)
        {
            HeroCompleteSweepRect.Opacity = 0;
            return;
        }

        var targetX = Math.Max(900, HeroGrid.ActualWidth + 220);
        var moveAnim = new DoubleAnimation
        {
            From = -220,
            To = targetX,
            Duration = TimeSpan.FromMilliseconds(560),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };

        var fadeAnim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(560)
        };
        fadeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fadeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220))));
        fadeAnim.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(560))));

        HeroSweepTransform.BeginAnimation(TranslateTransform.XProperty, moveAnim);
        HeroCompleteSweepRect.BeginAnimation(OpacityProperty, fadeAnim);
    }

    private void OnHeroGridSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateHeroArtAndTextBounds(e.NewSize.Width);
    }

    private void UpdateHeroArtAndTextBounds(double knownWidthDip = 0)
    {
        var heroWidth = knownWidthDip > 0 ? knownWidthDip : HeroGrid.ActualWidth;
        if (heroWidth <= 0)
            return;

        if (_isCompactLayout)
        {
            HeroGrid.MinHeight = 224;
            HeroArtLayer.HorizontalAlignment = HorizontalAlignment.Stretch;
            HeroArtLayer.Width = double.NaN;
            HeroArtEdgeFade.Visibility = Visibility.Collapsed;
            HeroContentPanel.MaxWidth = Math.Max(280, heroWidth * 0.78);
            PrimaryTaskTitleText.MaxWidth = Math.Max(240, heroWidth * 0.78 - 32);
        }
        else
        {
            // Tỷ lệ banner ~3,55:1 (GEMINI.md §2) và giữ trăng/kiếm khách/mái lầu trọn vẹn trong khung nhìn
            var targetMinHeight = Math.Clamp(heroWidth / 3.55, 248, 340);
            HeroGrid.MinHeight = targetMinHeight;

            var maxArtWidth = targetMinHeight * 3.45;
            if (heroWidth > maxArtWidth + 12)
            {
                HeroArtLayer.HorizontalAlignment = HorizontalAlignment.Right;
                HeroArtLayer.Width = maxArtWidth;
                HeroArtEdgeFade.Visibility = Visibility.Visible;
            }
            else
            {
                HeroArtLayer.HorizontalAlignment = HorizontalAlignment.Stretch;
                HeroArtLayer.Width = double.NaN;
                HeroArtEdgeFade.Visibility = Visibility.Collapsed;
            }

            // Chỉ đặt chữ ở nửa trái (~54% chiều rộng banner) để không đè lên kiếm khách, mặt trăng, mái lầu
            var textMax = Math.Max(420, heroWidth * 0.54);
            HeroContentPanel.MaxWidth = textMax;
            PrimaryTaskTitleText.MaxWidth = Math.Max(340, textMax - 48);
        }
    }

    private void OnQuickAddKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is TodayViewModel vm)
        {
            e.Handled = true;
            if (vm.AddTaskCommand.CanExecute(null))
                vm.AddTaskCommand.Execute(null);
        }
    }
}
