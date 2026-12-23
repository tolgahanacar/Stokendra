using Avalonia.Controls;
using Stokendra.ViewModels;
using System;

namespace Stokendra.Views;

public partial class DeleteStockCardWindow : Window
{
    public DeleteStockCardWindow()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is DeleteStockCardViewModel vm)
        {
            vm.CloseAction = (result) => Close(result);
        }
    }
}
