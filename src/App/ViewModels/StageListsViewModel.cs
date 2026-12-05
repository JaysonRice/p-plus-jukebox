using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPlusTracklistEditor.App.Services;
using PPlusTracklistEditor.Core.Library;
using PPlusTracklistEditor.Core.Menu;
using PPlusTracklistEditor.Core.Stages;

namespace PPlusTracklistEditor.App.ViewModels;

/// <summary>
/// The Stage Lists tab for one build: its 8 stage list presets (the lists you cycle with L/R on Random in the game).
/// Each stage is a starter, a counterpick, or not in the list. Saving lays out page 1 of the stage select screen as
/// the counterpicks (top row) then the starters (bottom row), and makes exactly those stages the list (Random picks
/// from them; X on Random bans the rest). Sync puts changed presets on the card.
/// </summary>
public sealed partial class StageListsViewModel : ObservableObject
{
    private readonly Build _build;
    private readonly StageSlotNames _names;
    private readonly Func<int, System.Windows.Media.ImageSource?> _iconFor;
    private StageListFile? _file;
    private string _loadedState = "";

    public StageListsViewModel(Build build)
    {
        _build = build;
        _names = build.Library.StageNames;
        _iconFor = StageIconCache.For(build.Library);
        foreach (int preset in build.StageListPresets()) Presets.Add(new StagePresetItem(preset));
        foreach (var p in Presets) p.Refresh(build);
        CanRename = build.CanRenamePresets;
        if (Presets.Count > 0) { _selectedPreset = Presets[0]; Load(); }
    }

    private static Window? Owner => Application.Current?.MainWindow;

    public string BuildName => _build.Name;
    public ObservableCollection<StagePresetItem> Presets { get; } = [];
    public bool HasPresets => Presets.Count > 0;

    /// <summary>Every stage, A to Z, each with its role picker.</summary>
    public ObservableCollection<StageTileViewModel> Stages { get; } = [];

    /// <summary>The list's starters and counterpicks, each in row order: two columns above the rest.</summary>
    public ObservableCollection<StageTileViewModel> ListedStarters { get; } = [];
    public ObservableCollection<StageTileViewModel> ListedCounterpicks { get; } = [];

    /// <summary>The stages not in the list, A to Z, matching the search.</summary>
    public ObservableCollection<StageTileViewModel> Unlisted { get; } = [];

    public bool HasListed => ListedStarters.Count + ListedCounterpicks.Count > 0;
    public bool NoMatches => Unlisted.Count == 0 && !string.IsNullOrWhiteSpace(SearchText);

    /// <summary>"Find a stage": filters the stages not in the list.</summary>
    [ObservableProperty] private string _searchText = "";

    partial void OnSearchTextChanged(string value) => UpdateSections();

    /// <summary>The list in page order: counterpicks, then starters.</summary>
    private readonly List<StageTileViewModel> _counterpicks = [], _starters = [];

    /// <summary>Page 1 as the game will draw it: each stage's icon at the game's spot for this many stages.</summary>
    public ObservableCollection<PreviewIcon> PreviewIcons { get; } = [];
    [ObservableProperty] private double _previewWidth = PreviewMaxWidth;
    [ObservableProperty] private double _previewHeight;

    // ---- which preset (asks about unsaved changes first) ----

    private StagePresetItem? _selectedPreset;
    public StagePresetItem? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (value is null || value == _selectedPreset) return;
            if (!ConfirmLeave()) { Application.Current.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(SelectedPreset))); return; }
            _selectedPreset = value;
            OnPropertyChanged();
            Load();
        }
    }

    public string Title => SelectedPreset is { } p ? p.Name : "";

    private void Load()
    {
        Stages.Clear();
        _counterpicks.Clear();
        _starters.Clear();
        SelectedStage = null;
        if (SelectedPreset is not { } preset) return;
        try { _file = _build.OpenStageList(preset.Index); }
        catch (Exception e) when (e is StageListFormatException or IOException)
        {
            _file = null;
            Dialogs.Error(Owner, $"This stage list couldn't be read: {e.Message}");
            UpdateSections();
            return;
        }

        var layout = StageListLayout.Read(_file, _build.StageRolesFor(preset.Index));
        var tiles = _file.Entries
            .GroupBy(e => e.TableIndex).Select(g => g.First())
            .Select(e => new StageTileViewModel(this, _file, e, _names.NameOf(e.SlotId), _iconFor(e.CosmeticId)))
            .ToDictionary(t => t.Entry.TableIndex);
        foreach (var e in layout.Counterpicks) { tiles[e.TableIndex].SetLoaded(StageRole.Counterpick, _counterpicks.Count); _counterpicks.Add(tiles[e.TableIndex]); }
        foreach (var e in layout.Starters) { tiles[e.TableIndex].SetLoaded(StageRole.Starter, _starters.Count); _starters.Add(tiles[e.TableIndex]); }
        foreach (var t in tiles.Values.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)) Stages.Add(t);

        LayoutNote = layout.FromRows ? null
            : "Page 1 of this preset also shows stages that aren't in its list. Saving lays page 1 out as just the list: counterpicks on top, starters below.";
        _loadedState = State();
        OnPropertyChanged(nameof(Title));
        Refresh();
    }

    // ---- editing ----

    public bool IsDirty => _file is not null && State() != _loadedState;

    /// <summary>Everything the user can change, as text: equal to the loaded state = nothing to save (so undoing a change clears it).</summary>
    private string State() =>
        _file is null ? "" :
        string.Join(",", _counterpicks.Select(t => t.Entry.TableIndex)) + "|" + string.Join(",", _starters.Select(t => t.Entry.TableIndex)) + "|" +
        string.Concat(Stages.Select(t => t.HasHazards ? '1' : '0'));

    /// <summary>A tile asks to change role. False = refused (the list is full).</summary>
    internal bool TryChangeRole(StageTileViewModel tile, StageRole role)
    {
        bool joining = tile.Role == StageRole.NotInList && role != StageRole.NotInList;
        if (joining && _counterpicks.Count + _starters.Count >= StageListLayout.MaxStages)
        {
            Dialogs.Info(Owner, $"A list can have up to {StageListLayout.MaxStages} stages. Take one out first.");
            return false;
        }
        _counterpicks.Remove(tile);
        _starters.Remove(tile);
        var group = role == StageRole.Counterpick ? _counterpicks : role == StageRole.Starter ? _starters : null;
        // Back where it was loaded (undoing a change leaves nothing to save), else at the end of its row.
        if (group is not null) group.Insert(role == tile.LoadedRole ? Math.Min(tile.LoadedPosition, group.Count) : group.Count, tile);
        if (joining) tile.ResetHazards();
        if (role == StageRole.NotInList && SelectedStage == tile) SelectedStage = null;
        return true;
    }

    internal void Refresh()
    {
        ScheduleSections();
        var list = _counterpicks.Concat(_starters).ToList();
        LayOutPreview(list);
        Counts = list.Count == 0 ? "No stages in this list yet."
            : $"{Plural(_counterpicks.Count, "counterpick")} on top, {Plural(_starters.Count, "starter")} below";
        RowWarning = list.Count > StageListLayout.MaxStages
            ? $"This preset has {list.Count} stages. Lists here hold up to {StageListLayout.MaxStages}: take some out to save it."
            : StageListLayout.RowProblem(_counterpicks.Count, _starters.Count);
        OnPropertyChanged(nameof(IsDirty));
        SaveCommand.NotifyCanExecuteChanged();
        DiscardCommand.NotifyCanExecuteChanged();
        ClearListCommand.NotifyCanExecuteChanged();
        MoveLeftCommand.NotifyCanExecuteChanged();
        MoveRightCommand.NotifyCanExecuteChanged();
        MakeStarterCommand.NotifyCanExecuteChanged();
        MakeCounterpickCommand.NotifyCanExecuteChanged();
    }

    // ---- the page 1 preview, true to the game ----

    private const double PreviewMaxWidth = 588, PixelsPerUnit = 12;

    /// <summary>
    /// The area every list of up to 10 stages fits in (game units, y up; plus a margin), so the frame keeps its size
    /// while stages are added. Bigger pages (stock presets) get their own bounds and a smaller scale.
    /// </summary>
    private static readonly StagePageLayout.Frame ListFrame = new(-25.5, 23.5, -13, 6);

    private void LayOutPreview(IReadOnlyList<StageTileViewModel> list)
    {
        PreviewIcons.Clear();
        var (width, height, spots) = StagePageLayout.Place(list.Count, PreviewMaxWidth, PixelsPerUnit,
            list.Count > StageListLayout.MaxStages && list.Count <= StageSelectSpots.MaxCount ? null : ListFrame);
        PreviewWidth = width;
        PreviewHeight = height;
        for (int i = 0; i < spots.Count; i++)
            PreviewIcons.Add(new PreviewIcon(list[i], spots[i].Left, spots[i].Top, spots[i].Width, spots[i].Height));
    }

    /// <summary>
    /// Fills "In this list" and the stages below it. A section is only refilled when its stages changed, so ticking a
    /// hazards box doesn't rebuild the rows (which would lose keyboard focus).
    /// </summary>
    private void UpdateSections()
    {
        string search = SearchText.Trim();
        Replace(ListedStarters, _starters);
        Replace(ListedCounterpicks, _counterpicks);
        Replace(Unlisted, Stages.Where(t => !t.InList && (search.Length == 0 || t.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase))));
        OnPropertyChanged(nameof(HasListed));
        OnPropertyChanged(nameof(NoMatches));
    }

    private bool _sectionsPending;

    /// <summary>
    /// Refills the sections once the current input is done. A role change comes from a stage's own picker, and moving
    /// the stage to another section removes that picker: doing it while the picker is still changing its selection
    /// throws ("Can only change SelectedItems collection in multiple selection modes").
    /// </summary>
    private void ScheduleSections()
    {
        if (Application.Current?.Dispatcher is not { } dispatcher) { UpdateSections(); return; }
        if (_sectionsPending) return;
        _sectionsPending = true;
        dispatcher.BeginInvoke(() => { _sectionsPending = false; UpdateSections(); }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private static void Replace(ObservableCollection<StageTileViewModel> section, IEnumerable<StageTileViewModel> stages)
    {
        var wanted = stages.ToList();
        if (section.SequenceEqual(wanted)) return;
        section.Clear();
        foreach (var t in wanted) section.Add(t);
    }

    private static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";

    [ObservableProperty] private string _counts = "";
    [ObservableProperty] private string? _rowWarning;
    [ObservableProperty] private string? _layoutNote;

    /// <summary>"Advanced: hazards": shows each stage's hazard box. Off by default, since what hazards do differs per stage.</summary>
    [ObservableProperty] private bool _showHazards;

    // ---- order within a row (the stage picked in the preview) ----

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MoveLeftCommand), nameof(MoveRightCommand), nameof(MakeStarterCommand),
                                nameof(MakeCounterpickCommand), nameof(TakeOutCommand))]
    [NotifyPropertyChangedFor(nameof(HasPicked))]
    private StageTileViewModel? _selectedStage;

    partial void OnSelectedStageChanged(StageTileViewModel? oldValue, StageTileViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsSelected = false;
        if (newValue is not null) newValue.IsSelected = true;
    }

    /// <summary>Clicking an icon picks it; clicking the picked one again lets it go.</summary>
    [RelayCommand]
    private void SelectStage(StageTileViewModel tile) => SelectedStage = SelectedStage == tile ? null : tile;

    private List<StageTileViewModel>? GroupOf(StageTileViewModel? t) =>
        t is null ? null : _counterpicks.Contains(t) ? _counterpicks : _starters.Contains(t) ? _starters : null;

    private bool CanMoveLeft() => GroupOf(SelectedStage) is { } g && g.IndexOf(SelectedStage!) > 0;
    private bool CanMoveRight() => GroupOf(SelectedStage) is { } g && g.IndexOf(SelectedStage!) < g.Count - 1;

    [RelayCommand(CanExecute = nameof(CanMoveLeft))]
    private void MoveLeft() => Move(-1);

    [RelayCommand(CanExecute = nameof(CanMoveRight))]
    private void MoveRight() => Move(1);

    private void Move(int by)
    {
        if (GroupOf(SelectedStage) is not { } g) return;
        int i = g.IndexOf(SelectedStage!);
        g.RemoveAt(i);
        g.Insert(i + by, SelectedStage!);
        Refresh();
    }

    /// <summary>
    /// Drag and drop in the preview: puts <paramref name="tile"/> right before or after <paramref name="target"/>, in
    /// the target's row (so dropping on the other row moves it there). With no target it goes to the end of
    /// <paramref name="emptyRow"/>, for a row that has no stages to drop next to.
    /// </summary>
    internal void MoveStage(StageTileViewModel tile, StageTileViewModel? target, bool after, StageRole emptyRow)
    {
        if (tile == target || GroupOf(tile) is not { } from) return;
        var to = target is null ? (emptyRow == StageRole.Counterpick ? _counterpicks : _starters) : GroupOf(target);
        if (to is null) return;
        from.Remove(tile);
        int index = target is null ? to.Count : to.IndexOf(target) + (after ? 1 : 0);
        to.Insert(index, tile);
        tile.MovedTo(ReferenceEquals(to, _counterpicks) ? StageRole.Counterpick : StageRole.Starter);
        Refresh();
    }

    /// <summary>True when the row has no stage other than <paramref name="tile"/>: nothing to drop next to.</summary>
    internal bool RowHasNoOthers(StageRole row, StageTileViewModel tile) => (row == StageRole.Counterpick ? _counterpicks : _starters).All(t => t == tile);

    private bool CanMakeStarter() => SelectedStage is { Role: StageRole.Counterpick };
    private bool CanMakeCounterpick() => SelectedStage is { Role: StageRole.Starter };

    /// <summary>Moves the picked stage to the bottom row.</summary>
    [RelayCommand(CanExecute = nameof(CanMakeStarter))]
    private void MakeStarter() => SetPickedRole(StageRole.Starter);

    /// <summary>Moves the picked stage to the top row.</summary>
    [RelayCommand(CanExecute = nameof(CanMakeCounterpick))]
    private void MakeCounterpick() => SetPickedRole(StageRole.Counterpick);

    [RelayCommand(CanExecute = nameof(HasPicked))]
    private void TakeOut() => SetPickedRole(StageRole.NotInList);

    public bool HasPicked => SelectedStage is not null;

    private void SetPickedRole(StageRole role)
    {
        if (SelectedStage is { } t) t.Role = role;
    }

    // ---- save / discard ----

    private bool CanSave() => IsDirty && _counterpicks.Count + _starters.Count <= StageListLayout.MaxStages;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => TrySave();

    public bool TrySave()
    {
        if (_file is null || SelectedPreset is not { } preset) return true;
        if (_counterpicks.Count + _starters.Count > StageListLayout.MaxStages)
        {
            Dialogs.Error(Owner, RowWarning ?? $"Lists hold up to {StageListLayout.MaxStages} stages.");
            return false;
        }
        try
        {
            _file.LayOutPageOne([.. _counterpicks.Select(t => t.Entry), .. _starters.Select(t => t.Entry)]);
            _build.SaveStageList(preset.Index, _file, new PresetRoles
            {
                Counterpicks = _counterpicks.Select(t => t.Entry.TableIndex).ToList(),
                Starters = _starters.Select(t => t.Entry.TableIndex).ToList(),
            });
            preset.Refresh(_build);
            Load();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Dialogs.Error(Owner, $"The stage list couldn't be saved: {e.Message}");
            return false;
        }
    }

    private bool CanClearList() => _file is not null && (_counterpicks.Count + _starters.Count) > 0;

    /// <summary>Takes every stage out of the list, so a new preset can be built by adding only the stages wanted. "Discard changes" brings them back.</summary>
    [RelayCommand(CanExecute = nameof(CanClearList))]
    private void ClearList()
    {
        if (!Dialogs.Confirm(Owner, "Take every stage out of this list and start from scratch?\n\nNothing is saved until you click Save, and \"Discard changes\" brings the stages back.")) return;
        foreach (var tile in _counterpicks.Concat(_starters).ToList()) TryChangeRole(tile, StageRole.NotInList);
        SelectedStage = null;
        Refresh();
    }

    [RelayCommand(CanExecute = nameof(IsDirty))]
    private void Discard()
    {
        if (!Dialogs.Confirm(Owner, "Throw away your unsaved changes to this stage list?")) return;
        Load();
    }

    /// <summary>Before switching preset or build, or closing: save, discard or stay. True = go ahead.</summary>
    public bool ConfirmLeave()
    {
        if (!IsDirty || SelectedPreset is not { } preset) return true;
        switch (Dialogs.AskSave(Owner, $"the stage list \"{preset.Name}\" in \"{_build.Name}\""))
        {
            case MessageBoxResult.Yes: return TrySave();
            case MessageBoxResult.No: Load(); return true;
            default: return false;
        }
    }

    // ---- renaming (written into the game's menu file on sync) ----

    public bool CanRename { get; }

    public string RenameHint => CanRename
        ? "Rename this preset. The game shows the new name the next time you put this build on your Project+."
        : "Preset names can't be changed: your Project+ folder's menu files (pf\\menu2) couldn't be read.";

    [RelayCommand]
    private void Rename()
    {
        if (!CanRename || SelectedPreset is not { } preset) return;
        string current = _build.PresetNamesOrStock[preset.Index];
        string prompt = $"New name for preset {preset.Index + 1} (up to {PresetNames.MaxLength} characters):" +
                        (preset.Index == 0 ? "\n\nThis one loads first, so its name usually ends with \"(L/R to swap preset)\" as a hint for players." : "");
        while (true)
        {
            string? name = Dialogs.PromptText(Owner, "Rename preset", prompt, current);
            if (name is null || name == current) return;
            try
            {
                _build.RenamePreset(preset.Index, name.Trim());
                preset.Refresh(_build);
                OnPropertyChanged(nameof(Title));
                return;
            }
            catch (MusicLibraryException e)
            {
                Dialogs.Error(Owner, e.Message);
                current = name; // let them fix it rather than retype it
            }
        }
    }
}

/// <summary>One of the 8 presets in the list on the left.</summary>
public sealed partial class StagePresetItem(int index) : ObservableObject
{
    public int Index { get; } = index;
    /// <summary>The name the game shows for it (this build's).</summary>
    [ObservableProperty] private string _name = "";

    /// <summary>"Preset 1 · 9 stages · loads first": its place in the L/R order and what's in it.</summary>
    [ObservableProperty] private string _details = "";

    public void Refresh(Build build)
    {
        Name = build.PresetNamesOrStock[Index];
        string where = $"Preset {Index + 1}";
        try
        {
            int on = build.OpenStageList(Index).OnStages.Count();
            Details = $"{where} · " + (on == 1 ? "1 stage" : $"{on} stages") + (Index == 0 ? " · loads first" : "");
        }
        catch (Exception e) when (e is StageListFormatException or IOException) { Details = $"{where} · can't be read"; }
    }

    public override string ToString() => $"{Name}, {Details}";
}

/// <summary>A stage's icon in the page 1 preview: where it goes (pixels from the frame's top left) and how big.</summary>
public sealed record PreviewIcon(StageTileViewModel Tile, double Left, double Top, double Width, double Height)
{
    public override string ToString() => Tile.Name;
}

/// <summary>A choice in a stage's role picker.</summary>
public sealed record StageRoleOption(StageRole Role, string Label)
{
    public static IReadOnlyList<StageRoleOption> All { get; } =
        [new(StageRole.NotInList, "Not in list"), new(StageRole.Counterpick, "Counterpick"), new(StageRole.Starter, "Starter")];

    public override string ToString() => Label; // what screen readers say for the choice
}

/// <summary>One stage: its role in the list, and hazards.</summary>
public sealed partial class StageTileViewModel(StageListsViewModel owner, StageListFile file, StageListEntry entry, string name,
                                               System.Windows.Media.ImageSource? icon) : ObservableObject
{
    public StageListEntry Entry { get; } = entry;
    public string Name { get; } = name;
    /// <summary>Its stage select icon from the build's menu file, or null (then the name is shown instead).</summary>
    public System.Windows.Media.ImageSource? Icon { get; } = icon;
    public IReadOnlyList<StageRoleOption> RoleOptions => StageRoleOption.All;

    private StageRole _role;
    public StageRole Role
    {
        get => _role;
        set
        {
            if (value == _role) return;
            if (!owner.TryChangeRole(this, value))
            {
                Application.Current.Dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(Role))); // put the picker back
                return;
            }
            _role = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(InList));
            owner.Refresh();
        }
    }

    public bool InList => _role != StageRole.NotInList;

    /// <summary>The list moved it to the other row (drag and drop): the same as picking the role, minus the "list is full" check.</summary>
    internal void MovedTo(StageRole role)
    {
        if (role == _role) return;
        _role = role;
        OnPropertyChanged(nameof(Role));
        OnPropertyChanged(nameof(InList));
    }

    /// <summary>What the hazard switch does here ("On: ... Off: ..."), or null when it isn't documented.</summary>
    public string? HazardNote { get; } = StageHazards.NoteFor(entry.SlotId);

    /// <summary>Tooltip for the hazard checkbox and the hazards-on marker.</summary>
    public string HazardTip => HazardNote ?? "Whether this stage starts with its hazards on.";
    public string HazardMarkerTip => HazardNote is null ? "Hazards on" : $"Hazards on. {HazardNote}";

    internal StageRole LoadedRole { get; private set; }
    internal int LoadedPosition { get; private set; }
    private bool _loadedHazards;

    /// <summary>Its role and place as loaded, so taking it out and putting it back restores both (and its hazards).</summary>
    internal void SetLoaded(StageRole role, int position)
    {
        _role = LoadedRole = role;
        LoadedPosition = position;
        _loadedHazards = file.HasHazards(Entry);
    }

    public bool HasHazards
    {
        get => file.HasHazards(Entry);
        set
        {
            if (value == HasHazards) return;
            file.SetHazards(Entry, value);
            OnPropertyChanged();
            owner.Refresh();
        }
    }

    /// <summary>
    /// A stage joining the list starts with the normal hazard setting (on for Fountain of Dreams only), unless it was in
    /// the list when loaded: then it gets its setting back.
    /// </summary>
    internal void ResetHazards()
    {
        file.SetHazards(Entry, LoadedRole != StageRole.NotInList ? _loadedHazards : StageListFile.StartsWithHazards(Entry.SlotId));
        OnPropertyChanged(nameof(HasHazards));
    }

    /// <summary>Picked in the page 1 preview (for moving left/right).</summary>
    [ObservableProperty] private bool _isSelected;

    public override string ToString() => Name; // what screen readers call it
}
