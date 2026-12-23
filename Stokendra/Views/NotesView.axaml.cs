using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Stokendra.Models;
using Stokendra.ViewModels;
using System;
using System.Linq;

namespace Stokendra.Views;

public partial class NotesView : UserControl
{
    private const double CheckBoxZoneWidth = 60.0;
    private const double MaxClickDriftPixels = 12.0;

    public NotesView()
    {
        InitializeComponent();

        var listBox = this.FindControl<ListBox>("NotesGrid");
        Func<bool>? isLastPressInCheckBoxZone = null;

        if (listBox != null)
        {
            isLastPressInCheckBoxZone = AttachSingleClickDeselect(listBox);

            listBox.SelectionChanged += (s, e) =>
            {
                if (DataContext is NotesViewModel vm)
                {
                    if (listBox.SelectedItems != null)
                    {
                        vm.SelectedNotes.ReplaceAll(listBox.SelectedItems.OfType<Note>());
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

            listBox.DoubleTapped += (s, e) =>
            {
                // Tik (CheckBox) bölgesine hızlıca iki kez tıklanması seçim aç/kapa içindir, düzenleme açmasın
                if (isLastPressInCheckBoxZone?.Invoke() == true)
                    return;

                if (DataContext is NotesViewModel vm && vm.CanEdit)
                {
                    if (vm.EditNoteCommand.CanExecute(listBox.SelectedItems))
                    {
                        vm.EditNoteCommand.Execute(listBox.SelectedItems);
                    }
                }
            };
        }

        Unloaded += (s, e) =>
        {
            if (DataContext is NotesViewModel vm)
            {
                vm.SelectedNotes.Clear();
                vm.SelectedNote = null;
            }
        };
    }

    /// <summary>
    /// Avalonia ListBox'ın doğal Ctrl/Shift/Çoklu seçim davranışına hiç müdahale etmeden (e.Handled değiştirmeden),
    /// yalnızca zaten seçili olan tek nota tekrar tıklandığında PointerReleased sonrasında seçimi kaldırır.
    /// Pointer capture nedeniyle PointerReleased anında e.Source ListBox'ın kendisi olsa bile basılan konumu koruyarak güvenle çalışır.
    /// </summary>
    public static Func<bool> AttachSingleClickDeselect(ListBox listBox)
    {
        int? armedDeselectNoteId = null;
        Point pressPosition = default;
        bool lastPressInCheckBoxZone = false;

        listBox.AddHandler(
            InputElement.PointerPressedEvent,
            (object? _, PointerPressedEventArgs e) =>
            {
                armedDeselectNoteId = null;
                lastPressInCheckBoxZone = false;

                var point = e.GetCurrentPoint(listBox);
                if (!point.Properties.IsLeftButtonPressed)
                    return;

                var modifiers = e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Meta);
                if (modifiers != KeyModifiers.None)
                    return;

                var sourceVisual = e.Source as Visual;
                if (sourceVisual?.FindAncestorOfType<ScrollBar>(includeSelf: true) != null)
                    return;

                var item = ResolveClickedListBoxItem(listBox, sourceVisual, point.Position);
                var clickedNote = (item?.DataContext as Note) ?? ((e.Source as StyledElement)?.DataContext as Note);
                if (clickedNote == null)
                    return;

                bool inCheckBoxZone = item != null && item.GetVisualRoot() != null && e.GetPosition(item).X <= CheckBoxZoneWidth;
                lastPressInCheckBoxZone = inCheckBoxZone;

                // Gövdeye çift tıklama düzenleme açar; ancak tik kutusuna hızlı tıklama her zaman seçimi bırakabilsin
                if (e.ClickCount > 1 && !inCheckBoxZone)
                    return;

                if (IsSameSingleSelectedNote(listBox, clickedNote.Id))
                {
                    armedDeselectNoteId = clickedNote.Id;
                    pressPosition = point.Position;
                }
            },
            RoutingStrategies.Tunnel);

        listBox.AddHandler(
            InputElement.PointerReleasedEvent,
            (object? _, PointerReleasedEventArgs e) =>
            {
                if (armedDeselectNoteId is not int targetId)
                    return;

                armedDeselectNoteId = null;

                if (e.InitialPressMouseButton != MouseButton.Left)
                    return;

                var modifiers = e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Alt | KeyModifiers.Meta);
                if (modifiers != KeyModifiers.None)
                    return;

                var releasePos = e.GetPosition(listBox);
                if (Math.Abs(releasePos.X - pressPosition.X) > MaxClickDriftPixels ||
                    Math.Abs(releasePos.Y - pressPosition.Y) > MaxClickDriftPixels)
                {
                    return;
                }

                // Pointer capture nedeniyle e.Source ListBox'a dönüşebildiği için basış konumu ve aktif tekli ID eşleşmesi yeterlidir
                if (IsSameSingleSelectedNote(listBox, targetId))
                {
                    listBox.UnselectAll();
                }
            },
            RoutingStrategies.Bubble,
            handledEventsToo: true);

        return () => lastPressInCheckBoxZone;
    }

    private static ListBoxItem? ResolveClickedListBoxItem(ListBox listBox, Visual? sourceVisual, Point positionInListBox)
    {
        var fromSource = sourceVisual?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        if (fromSource != null)
            return fromSource;

        if (listBox.GetVisualRoot() != null)
        {
            var hitVisual = listBox.InputHitTest(positionInListBox) as Visual;
            return hitVisual?.FindAncestorOfType<ListBoxItem>(includeSelf: true);
        }

        return null;
    }

    public static bool IsSameSingleSelectedNote(ListBox listBox, int clickedNoteId)
    {
        return listBox.SelectedItems is { Count: 1 } selected
               && selected[0] is Note currentSelected
               && currentSelected.Id == clickedNoteId;
    }
}
