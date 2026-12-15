using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stokendra.Data.Interfaces;
using Stokendra.Infrastructure;
using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;

namespace Stokendra.ViewModels;

public partial class DepartmentsViewModel : ViewModelBase
{
    private readonly IDepartmentRepository _departments;
    private readonly IDialogService _dialogService;
    [ObservableProperty] private string _newDepartmentName = "";
    [ObservableProperty] private string? _selectedDepartment;
    [ObservableProperty] private bool _isLoading;
    private bool _isLoaded;

    public BulkObservableCollection<string> Departments { get; } = new();

    public DepartmentsViewModel(IDepartmentRepository departments, IDialogService dialogService)
    {
        _departments = departments;
        _dialogService = dialogService;

        DataEvents.DataChanged += OnDataChanged;
    }

    private void OnDataChanged(DataDomain domain)
    {
        if (domain == DataDomain.Departments)
        {
            _isLoaded = false;
        }
    }

    public async Task EnsureLoadedAsync()
    {
        if (_isLoaded) return;
        await LoadAsync();
    }

    public async Task LoadAsync()
    {
        IsLoading = true;
        try
        {
            var list = await _departments.GetAllAsync();
            Departments.ReplaceAll(list);
            _isLoaded = true;
        }
        catch (Exception ex)
        {
            AppLogger.LogError("Departments load error", ex);
        }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    public async Task Add()
    {
        if (!EnsureCanEditForSession()) return;
        if (string.IsNullOrWhiteSpace(NewDepartmentName)) return;

        try
        {
            await _departments.AddAsync(NewDepartmentName);
            DataEvents.NotifyChanged(DataDomain.Departments);
            await LoadAsync();
            NewDepartmentName = "";
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync(LocalizationManager.L("error"), string.Format(LocalizationManager.L("dept_added_failed"), ex.Message));
        }
    }

    [RelayCommand]
    public async Task Delete(string? dept)
    {
        if (!EnsureCanEditForSession()) return;
        string targetDept = string.IsNullOrWhiteSpace(dept) ? SelectedDepartment ?? "" : dept;
        if (string.IsNullOrWhiteSpace(targetDept)) return;

        bool confirm = await _dialogService.ShowConfirmAsync(LocalizationManager.L("dept_delete_confirm_title"), string.Format(LocalizationManager.L("dept_delete_confirm_msg"), targetDept));
        if (!confirm) return;

        try
        {
            await _departments.DeleteAsync(targetDept);
            DataEvents.NotifyChanged(DataDomain.Departments);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            await _dialogService.ShowMessageAsync(LocalizationManager.L("error"), string.Format(LocalizationManager.L("dept_deleted_failed"), ex.Message));
        }
    }

    [RelayCommand]
    public async Task Edit(string? oldName)
    {
        if (!EnsureCanEditForSession()) return;
        string targetDept = string.IsNullOrWhiteSpace(oldName) ? SelectedDepartment ?? "" : oldName;
        if (string.IsNullOrWhiteSpace(targetDept)) return;

        var vm = new PromptViewModel(LocalizationManager.L("edit_dept_title"), string.Format(LocalizationManager.L("edit_dept_prompt"), targetDept), targetDept);
        if (await _dialogService.ShowDialogAsync(vm))
        {
            var newName = vm.InputText?.Trim();
            if (string.IsNullOrWhiteSpace(newName) || newName == targetDept) return;

            try
            {
                await _departments.UpdateAsync(targetDept, newName);
                DataEvents.NotifyChanged(DataDomain.Departments);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                await _dialogService.ShowMessageAsync(LocalizationManager.L("error"), string.Format(LocalizationManager.L("dept_update_failed"), ex.Message));
            }
        }
    }

    public override void RefreshSession()
    {
        base.RefreshSession();
        _isLoaded = false;
    }
}
