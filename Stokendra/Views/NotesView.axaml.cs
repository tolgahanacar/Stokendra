using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Stokendra.Models;
using Stokendra.ViewModels;
using System.Linq;

namespace Stokendra.Views;

public partial class NotesView : UserControl
{
    private readonly ListBox? _listBox;

    public NotesView()
    {
        InitializeComponent();

        Unloaded += (s, e) =>
        {
            if (DataContext is NotesViewModel vm)
            {
                vm.SelectedNotes.Clear();
                vm.SelectedNote = null;
            }
        };

        _listBox = this.FindControl<ListBox>("NotesGrid");
        if (_listBox != null)
        {
            _listBox.AddHandler(InputElement.PointerPressedEvent, NotesGrid_PointerPressed, RoutingStrategies.Tunnel);

            _listBox.SelectionChanged += (s, e) =>
            {
                if (DataContext is NotesViewModel vm)
                {
                    if (_listBox.SelectedItems != null)
                    {
                        vm.SelectedNotes.ReplaceAll(_listBox.SelectedItems.OfType<Note>());
                    }
                    else
                    {
                        vm.SelectedNotes.Clear();
                    }
                    if (vm.SelectedNotes.Count == 1)
                    {
                        vm.SelectedNote = vm.SelectedNotes[0];
                    }
                    else if (vm.SelectedNotes.Count >= 2)
                    {
                        // Show the last clicked note in the preview panel
                        if (e.AddedItems.Count > 0 && e.AddedItems[e.AddedItems.Count - 1] is Note lastClicked)
                        {
                            vm.SelectedNote = lastClicked;
                        }
                        else if (vm.SelectedNote == null || !vm.SelectedNotes.Contains(vm.SelectedNote))
                        {
                            vm.SelectedNote = vm.SelectedNotes[^1];
                        }
                    }
                    else if (vm.SelectedNotes.Count == 0)
                    {
                        vm.SelectedNote = null;
                    }
                }
            };

            _listBox.DoubleTapped += (s, e) =>
            {
                if (DataContext is NotesViewModel vm && vm.CanEdit)
                {
                    if (vm.EditNoteCommand.CanExecute(_listBox.SelectedItems))
                    {
                        vm.EditNoteCommand.Execute(_listBox.SelectedItems);
                    }
                }
            };
        }
    }

    private void NoteCheckBox_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_listBox == null || sender is not Control control) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        var listBoxItem = control.FindAncestorOfType<ListBoxItem>();
        if (listBoxItem != null)
        {
            ToggleItemSelection(_listBox, listBoxItem);
            e.Handled = true;
        }
    }

    private void NotesGrid_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_listBox == null) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        var sourceVisual = e.Source as Avalonia.Visual;
        if (sourceVisual?.FindAncestorOfType<ScrollBar>() != null)
            return;

        // Tik (CheckBox) alanı kendi handler'ında toggle işlemi yapar
        if (sourceVisual is Control ctrl
            && ctrl.FindAncestorOfType<Border>(includeSelf: true) is { Tag: "NoteCheckBox" })
        {
            return;
        }

        var listBoxItem = (sourceVisual as ListBoxItem) ?? sourceVisual?.FindAncestorOfType<ListBoxItem>();

        // Çift tıklamanın 2. vuruşunda öğenin seçili kalmasını garanti et (düzenleme modunu açabilmek için)
        if (e.ClickCount >= 2 && listBoxItem != null)
        {
            if (!listBoxItem.IsSelected)
                listBoxItem.IsSelected = true;
            return;
        }

        var modifiers = e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta);
        if (modifiers != KeyModifiers.None || e.ClickCount != 1)
            return;

        if (listBoxItem == null)
        {
            // Kartların dışındaki boş alana tıklanırsa seçimi temizle
            _listBox.SelectedItems?.Clear();
            return;
        }

        // Yalnızca 1 not seçiliyken aynı nota tekrar tıklanırsa seçimi bırak
        if (ShouldDeselectSingleSelectedItem(_listBox.SelectedItems?.Count ?? 0, listBoxItem.IsSelected))
        {
            listBoxItem.IsSelected = false;
            _listBox.SelectedItems?.Clear();
            e.Handled = true;
        }
    }

    public static bool ShouldDeselectSingleSelectedItem(int selectedCount, bool isTargetSelected)
        => selectedCount == 1 && isTargetSelected;

    public static void ToggleItemSelection(ListBox listBox, ListBoxItem item)
    {
        if (item.DataContext != null && listBox.SelectedItems != null)
        {
            if (listBox.SelectedItems.Contains(item.DataContext))
                listBox.SelectedItems.Remove(item.DataContext);
            else
                listBox.SelectedItems.Add(item.DataContext);
        }
        else
        {
            item.IsSelected = !item.IsSelected;
        }
    }
}
