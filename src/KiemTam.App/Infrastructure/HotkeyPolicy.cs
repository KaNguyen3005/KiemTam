using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace KiemTam.App.Infrastructure;

public static class HotkeyPolicy
{
    public static bool ShouldHandleF8(
        bool isRepeat,
        bool isDialogOpen,
        bool isRestMode,
        DependencyObject? focusedElement)
    {
        if (isRepeat || isDialogOpen || isRestMode)
            return false;

        if (IsTextInputControl(focusedElement))
            return false;

        return true;
    }

    public static bool IsTextInputControl(DependencyObject? element)
    {
        if (element == null)
            return false;

        if (element is TextBoxBase or PasswordBox or DatePickerTextBox)
            return true;

        if (element is ComboBox combo && combo.IsEditable)
            return true;

        return false;
    }

    public static bool ShouldHideToTrayOnClose(bool isExplicitExit, bool isTrayAvailable)
    {
        if (isExplicitExit)
            return false;
        return isTrayAvailable;
    }
}
