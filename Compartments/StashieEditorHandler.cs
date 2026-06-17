using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ImGuiNET;
using Stashie.Classes;
using static Stashie.StashieCore;
using Vector2N = System.Numerics.Vector2;

namespace Stashie.Compartments;

public class StashieEditorHandler
{
    public const string OverwritePopup = "Overwrite?";
    public const string FilterEditPopup = "Stashie Filter (Multi-Line)";
    public static string _editorGroupFilter = "";
    public static string _editorQueryFilter = "";
    public static string _editorQueryContentFilter = "";
    public static string FileSaveName = "";
    public static string SelectedFileName = "";

    // Auto-save (debounced) of the in-memory editor model to the current filter file.
    public static bool AutoSave = true;
    private static string _lastSavedJson;
    private static string _pendingJson;
    private static DateTime _pendingSince;
    private static string _autoSaveStatus = "";

    public static List<string> _files = [];
    public static FilterEditor.Filter condEditValue = new();
    public static FilterEditor.Filter tempCondValue = new();
    public static FilterEditorOld.FilterParent tempConversion = new();

    #region Filter Editor Seciton

    public static void ConverterMenu()
    {
        ImGui.TextUnformatted("This does not alter the main settings, this is only a filter file editor");

        ImGui.Spacing();

        if (ImGui.Button("Save Filter to File"))
            SaveCurrentFilter();
        ImGui.SameLine();
        ImGui.Checkbox("Auto-save on edit", ref AutoSave);
        ImGui.SameLine();
        var target = !string.IsNullOrEmpty(FileSaveName) ? FileSaveName : SelectedFileName;
        ImGui.TextDisabled(string.IsNullOrEmpty(target)
            ? "(no file selected - set a name in Load / Save)"
            : $"-> {target}.json   {_autoSaveStatus}");

        ImGui.Spacing();

        if (!ImGui.Button("\nConvert Old .ifl To New .json\nOld files will not be altered.\n "))
            return;

        foreach (var file in FileManager.GetFilesWithExtension(Main.ConfigDirectory, ".ifl"))
            if (!FileManager.TryLoadFile<FilterEditorOld.FilterParent>(file, ".ifl", obj =>
                {
                    var oldData = obj;
                    var newData = new FilterEditor.FilterParent
                    {
                        ParentMenu = oldData.ParentMenu.Select(pm => new FilterEditor.ParentMenu
                        {
                            MenuName = pm.MenuName,
                            Filters = pm.Filters.Select(f => new FilterEditor.Filter
                            {
                                FilterName = f.FilterName,
                                RawQuery = string.Join("\n", f.RawQuery),
                                Shifting = f.Shifting,
                                Affinity = f.Affinity
                            }).ToList()
                        }).ToList()
                    };

                    FileManager.SaveToFile(newData, file);
                }))
                Main.LogError($"Failed to load file, is it possible its not an older style?\n\t{file}", 15);
    }

    // Writes the in-memory editor model to the current filter file. If that file is the one the
    // stashing engine is using, run the full config reload (rules + tab-assignment menu) so edits
    // take effect without a manual "Reload config".
    public static void SaveCurrentFilter()
    {
        var name = !string.IsNullOrEmpty(FileSaveName) ? FileSaveName : SelectedFileName;
        if (string.IsNullOrEmpty(name))
        {
            Main.LogError("[Stashie] No filter file selected - set a name in Load / Save first.", 5);
            return;
        }

        FileManager.SaveToFile(Main.Settings.CurrentFilterOptions, name);
        try { _lastSavedJson = Newtonsoft.Json.JsonConvert.SerializeObject(Main.Settings.CurrentFilterOptions); }
        catch { /* ignore */ }
        _pendingJson = null;
        _autoSaveStatus = $"saved {DateTime.Now:HH:mm:ss}";

        if (name == Main.Settings.FilterFile.Value)
            StashieSettingsHandler.ReloadConfig();
    }

    // Called every frame the Filter Editor tab is open. Writes the editor model to the current
    // file ~1s after edits settle, then reloads it into the running stashing engine when it's the
    // active filter file — so edits take effect live without a manual Save/reload. The 1s debounce
    // keeps the reload from firing on every keystroke.
    public static void AutoSaveTick()
    {
        if (!AutoSave) return;

        var name = !string.IsNullOrEmpty(FileSaveName) ? FileSaveName : SelectedFileName;
        if (string.IsNullOrEmpty(name) || Main.Settings.CurrentFilterOptions?.ParentMenu == null)
            return;

        string json;
        try { json = Newtonsoft.Json.JsonConvert.SerializeObject(Main.Settings.CurrentFilterOptions); }
        catch { return; }

        if (_lastSavedJson == null) { _lastSavedJson = json; return; } // baseline; don't save on open
        if (json == _lastSavedJson) { _pendingJson = null; return; }   // nothing changed

        // Debounce: wait for edits to settle (~1s of no further changes) before writing.
        if (json != _pendingJson) { _pendingJson = json; _pendingSince = DateTime.Now; return; }
        if ((DateTime.Now - _pendingSince).TotalSeconds < 1.0) return;

        FileManager.SaveToFile(Main.Settings.CurrentFilterOptions, name);
        _lastSavedJson = json;
        _pendingJson = null;

        // Full config reload (engine rules + tab-assignment menu) when the saved file is the active
        // filter file, mirroring the manual "Reload config" button so auto-saved edits apply live
        // without it. GenerateTabMenu alone was missing before, so new filters didn't show up in the
        // tab list until a manual reload.
        var reloaded = name == Main.Settings.FilterFile.Value;
        if (reloaded) StashieSettingsHandler.ReloadConfig();
        _autoSaveStatus = $"{(reloaded ? "auto-saved + reloaded" : "auto-saved")} {DateTime.Now:HH:mm:ss}";
    }

    public static void DrawEditorMenu()
    {
        if (Main.Settings.CurrentFilterOptions?.ParentMenu == null)
            return;

        AutoSaveTick();

        if (!ImGui.CollapsingHeader("Filters", ImGuiTreeNodeFlags.DefaultOpen))
            return;

        FilterBuilderEditor.Draw();
    }

    private static void BeginFilterEditWindow(int parentIndex, int filterIndex,
        List<FilterEditor.ParentMenu> parentMenu)
    {
        if (Editor.GroupIndex != parentIndex || Editor.FilterIndex != filterIndex) return;

        if (!ImGui.Begin("Edit Stashie Filter", ImGuiWindowFlags.None))
        {
            ImGui.End();
            return;
        }

        var groupName = parentMenu[parentIndex].MenuName;
        var filterName = parentMenu[parentIndex].Filters[filterIndex].FilterName;

        ImGui.BulletText(
            $"Editing: Group[{(!string.IsNullOrEmpty(groupName) ? groupName : Editor.GroupIndex + 1)}] => Filter[{(!string.IsNullOrEmpty(filterName) ? filterName : Editor.FilterIndex + 1)}]");

        if (ImGui.Button("Save"))
        {
            parentMenu[parentIndex].Filters[filterIndex] = tempCondValue;
            ResetEditingIdentifiers();
        }

        ImGui.SameLine();

        if (ImGui.Button("Revert"))
            tempCondValue = new FilterEditor.Filter
            {
                FilterName = condEditValue.FilterName, Affinity = condEditValue.Affinity,
                RawQuery = condEditValue.RawQuery, Shifting = condEditValue.Shifting
            };

        ImGui.SameLine();

        if (ImGui.Button("Close")) ResetEditingIdentifiers();

        CheckboxWithTooltip("Shifting", ref tempCondValue.Shifting, "Holds Shift to bypass Tab Affinity.");
        CheckboxWithTooltip("Affinity", ref tempCondValue.Affinity,
            "Assumes Affinity is set and won't change to selected stash tab\nwhen stashing items.");

        ImGui.InputTextMultiline("##text_edit", ref tempCondValue.RawQuery, 15000, ImGui.GetContentRegionAvail(),
            ImGuiInputTextFlags.AllowTabInput);

        ImGui.End();
    }

    public static void CheckboxWithTooltip(string label, ref bool value, string tooltip)
    {
        ImGui.Checkbox(label, ref value);
        ImGui.SameLine();
        ImGui.TextDisabled("(?)");
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.None)) ImGui.SetTooltip(tooltip);
    }

    private static void ResetEditingIdentifiers()
    {
        Editor = new EditorRecord(-1, -1);
    }

    private static bool IsCurrentEditorContext(int groupIndex, int stepIndex)
    {
        return Editor.FilterIndex == stepIndex && Editor.GroupIndex == groupIndex;
    }

    private static EditorRecord Editor = new(-1, -1);

    private record EditorRecord(int GroupIndex, int FilterIndex);

    public static void SaveLoadMenu()
    {
        if (!ImGui.CollapsingHeader($"Load / Save##{Main.Name}Load / Save", ImGuiTreeNodeFlags.DefaultOpen))
            return;

        ImGui.Indent();
        ImGui.InputTextWithHint("##SaveAs", "File Path...", ref FileSaveName, 100);
        ImGui.SameLine();

        if (ImGui.Button("Save To File"))
        {
            _files = FileManager.GetFilesWithExtension(Main.ConfigDirectory, ".json");

            // Sanitize the file name by replacing invalid characters
            foreach (var c in Path.GetInvalidFileNameChars())
                FileSaveName = FileSaveName.Replace(c, '_');

            if (!string.IsNullOrEmpty(FileSaveName))
            {
                if (_files.Contains(FileSaveName))
                    ImGui.OpenPopup(OverwritePopup);
                else
                    FileManager.SaveToFile(Main.Settings.CurrentFilterOptions, FileSaveName);
            }
        }

        ImGui.Separator();

        if (ImGui.BeginCombo("Load File##LoadNewFile", SelectedFileName))
        {
            _files = FileManager.GetFilesWithExtension(Main.ConfigDirectory, ".json");

            foreach (var fileName in _files)
            {
                var isSelected = SelectedFileName == fileName;

                if (ImGui.Selectable(fileName, isSelected))
                {
                    SelectedFileName = fileName;
                    FileSaveName = fileName;
                    FileManager.TryLoadFile<FilterEditor.FilterParent>(fileName, ".json", loadedFilter =>
                    {
                        Main.Settings.CurrentFilterOptions = loadedFilter;
                        ResetEditingIdentifiers();
                    });
                }

                if (isSelected) ImGui.SetItemDefaultFocus();
            }

            ImGui.EndCombo();
        }

        ImGui.Separator();

        if (ImGui.Button("Open Filter Folder"))
        {
            var configDir = Path.Combine(Path.GetDirectoryName(Main.ConfigDirectory), "Stashie");

            if (!Directory.Exists(configDir))
                Main.LogError($"Path Doesn't Exist\n{configDir}");
            else
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = configDir
                });
        }

        ImGui.Unindent();

        if (ShowButtonPopup(OverwritePopup, ["Are you sure?", "STOP"], out var saveSelectedIndex))
            if (saveSelectedIndex == 0)
                FileManager.SaveToFile(Main.Settings.CurrentFilterOptions, FileSaveName);
    }

    public static bool ShowButtonPopup(string popupId, List<string> items, out int selectedIndex)
    {
        selectedIndex = -1;
        var isItemClicked = false;
        var showPopup = true;

        if (!ImGui.BeginPopupModal(popupId, ref showPopup,
                ImGuiWindowFlags.NoResize | ImGuiWindowFlags.AlwaysAutoResize)) return false;

        for (var i = 0; i < items.Count; i++)
        {
            if (ImGui.Button(items[i]))
            {
                selectedIndex = i;
                isItemClicked = true;
                ImGui.CloseCurrentPopup();
            }

            ImGui.SameLine();
        }

        ImGui.EndPopup();
        return isItemClicked;
    }

    #endregion
}