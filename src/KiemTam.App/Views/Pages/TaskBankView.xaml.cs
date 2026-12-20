using System.Windows.Controls;
using System.Windows.Input;
using KiemTam.App.ViewModels;

namespace KiemTam.App.Views.Pages;

public partial class TaskBankView : UserControl
{
    public TaskBankView()
    {
        InitializeComponent();
    }

    private void OnNewTaskKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is TaskBankViewModel vm)
        {
            e.Handled = true;
            if (vm.AddTaskCommand.CanExecute(null))
                vm.AddTaskCommand.Execute(null);
        }
    }
}
