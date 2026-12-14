using System;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace ZuneCommon.Ui.Anim;

/// <summary>Settings card for seasonal animations: on/off, intensity, area, focus pause and the theme list.</summary>
public static class SeasonalAnimationSettingsUi {
    /// <param name="save">Called after a change: a checkbox or combo at once, a slider or day field when released.</param>
    /// <param name="animator">For the Preview buttons; null hides them.</param>
    public static void Draw(SeasonalAnimationSettings settings, Action save, SeasonalAnimator? animator = null) {
        using var card = ImUi.Card("Seasonal Animations", FontAwesomeIcon.Snowflake);

        var enabled = settings.Enabled;
        if (ImGui.Checkbox("Show seasonal animations##SeasonalEnabled", ref enabled)) {
            settings.Enabled = enabled;
            save();
        }
        ImUi.ToolTip("Themed animations in the main window on dates such as Christmas, New Year or Halloween.");

        using (ImRaii.Disabled(!settings.Enabled)) {
            var intensity = settings.Intensity;
            ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
            // Applied live while dragging, saved (and synced) on release.
            if (ImGui.SliderFloat("Intensity##SeasonalIntensity", ref intensity, 0.1f, ParticleEffectBase.MaxIntensity, "%.1f"))
                settings.Intensity = intensity;
            if (ImGui.IsItemDeactivatedAfterEdit())
                save();
            ImUi.ToolTip("How many particles: lower is subtler and lighter on every client.");

            ImGui.SetNextItemWidth(200 * ImGuiHelpers.GlobalScale);
            using (var combo = ImRaii.Combo("Area##SeasonalArea", AreaLabel(settings.Area))) {
                if (combo) {
                    foreach (var area in (ReadOnlySpan<SeasonalAnimationArea>)[SeasonalAnimationArea.Window, SeasonalAnimationArea.Sidebar, SeasonalAnimationArea.Content]) {
                        if (ImGui.Selectable(AreaLabel(area), area == settings.Area)) {
                            settings.Area = area;
                            save();
                        }
                    }
                }
            }

            var pause = settings.PauseWhenUnfocused;
            if (ImGui.Checkbox("Pause while the game window is not focused##SeasonalPause", ref pause)) {
                settings.PauseWhenUnfocused = pause;
                save();
            }

            ImGui.Spacing();
            DrawThemes(settings, save, animator);
        }
    }

    private static string AreaLabel(SeasonalAnimationArea area) => area switch {
        SeasonalAnimationArea.Window => "Whole window",
        SeasonalAnimationArea.Sidebar => "Sidebar only",
        SeasonalAnimationArea.Content => "Page content only",
        _ => area.ToString(),
    };

    private static void DrawThemes(SeasonalAnimationSettings settings, Action save, SeasonalAnimator? animator) {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var active = settings.ActiveOn(today);
        ImGui.TextDisabled($"Today: {active?.Name ?? "no theme"}");

        var scale = ImGuiHelpers.GlobalScale;
        var flags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.BordersOuterH | ImGuiTableFlags.PadOuterX;
        using var table = ImRaii.Table("##SeasonalThemes", animator != null ? 5 : 4, flags);
        if (!table)
            return;

        ImGui.TableSetupColumn("Show", ImGuiTableColumnFlags.WidthFixed, 40f * scale);
        ImGui.TableSetupColumn("Theme", ImGuiTableColumnFlags.WidthFixed, 150f * scale);
        ImGui.TableSetupColumn("Period", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Custom", ImGuiTableColumnFlags.WidthFixed, 50f * scale);
        if (animator != null)
            ImGui.TableSetupColumn("##Preview", ImGuiTableColumnFlags.WidthFixed, 30f * scale);
        ImGui.TableHeadersRow();

        foreach (var theme in AnimationThemes.All) {
            using var id = ImRaii.PushId(theme.Id);
            var entry = settings.Find(theme.Id);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            var shown = entry?.Enabled ?? true;
            if (ImGui.Checkbox("##Shown", ref shown)) {
                settings.GetOrAdd(theme).Enabled = shown;
                save();
            }

            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            using (ImRaii.PushFont(UiBuilder.IconFont))
                ImGui.TextUnformatted(theme.Icon.ToIconString());
            ImGui.SameLine();
            if (theme == active)
                ImGui.TextColored(ImGuiColors.HealerGreen, theme.Name);
            else
                ImGui.TextUnformatted(theme.Name);

            ImGui.TableNextColumn();
            DrawPeriod(theme, entry, today, save, settings);

            ImGui.TableNextColumn();
            var custom = entry?.CustomPeriod ?? false;
            if (ImGui.Checkbox("##Custom", ref custom)) {
                var e = settings.GetOrAdd(theme);
                if (custom)
                    e.CustomPeriod = true;
                else
                    e.ResetPeriod(theme.Period);
                save();
            }
            ImUi.ToolTip("Use your own dates instead of the built-in ones");

            if (animator != null) {
                ImGui.TableNextColumn();
                if (ImUi.IconButton(FontAwesomeIcon.Play, "##Preview", $"Preview {theme.Name} for 20 seconds"))
                    animator.Preview(theme);
            }
        }
    }

    private static void DrawPeriod(AnimationTheme theme, SeasonalThemeSettings? entry, DateOnly today, Action save, SeasonalAnimationSettings settings) {
        if (entry is not { CustomPeriod: true }) {
            var period = settings.PeriodOf(theme);
            ImGui.AlignTextToFramePadding();
            if (period is EasterPeriod) {
                // Easter moves every year: show this year's dates, and the rule in the tooltip.
                var (start, end) = period.ForYear(today.Year);
                ImGui.TextUnformatted($"{start:dd'/'MM} - {end:dd'/'MM} (Easter {EasterPeriod.EasterSunday(today.Year):dd'/'MM})");
                ImUi.ToolTip($"Easter Sunday moves every year. This theme runs from {period}.");
            } else {
                ImGui.TextUnformatted(period.ToString() ?? string.Empty);
            }
            return;
        }

        var w = 34f * ImGuiHelpers.GlobalScale;
        var changed = false;
        if (theme.Period is EasterPeriod) {
            // "[3] days before to [1] after Easter (05/04)", then this year's dates.
            changed |= DayField("##Before", entry.DaysBefore, w, 0, 60, v => entry.DaysBefore = v);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("days before to");
            ImGui.SameLine();
            changed |= DayField("##After", entry.DaysAfter, w, 0, 60, v => entry.DaysAfter = v);
            ImGui.SameLine();
            var (start, end) = entry.ToPeriod(theme.Period).ForYear(today.Year);
            ImGui.TextUnformatted($"after Easter ({EasterPeriod.EasterSunday(today.Year):dd'/'MM})");
            ImUi.ToolTip($"This year: {start:dd'/'MM} - {end:dd'/'MM}");
        } else {
            changed |= DayField("##StartDay", entry.StartDay, w, 1, 31, v => entry.StartDay = v);
            ImGui.SameLine(0, 2);
            ImGui.TextUnformatted("/");
            ImGui.SameLine(0, 2);
            changed |= DayField("##StartMonth", entry.StartMonth, w, 1, 12, v => entry.StartMonth = v);
            ImGui.SameLine();
            ImGui.TextUnformatted("-");
            ImGui.SameLine();
            changed |= DayField("##EndDay", entry.EndDay, w, 1, 31, v => entry.EndDay = v);
            ImGui.SameLine(0, 2);
            ImGui.TextUnformatted("/");
            ImGui.SameLine(0, 2);
            changed |= DayField("##EndMonth", entry.EndMonth, w, 1, 12, v => entry.EndMonth = v);
        }

        if (changed)
            save();
    }

    /// <summary>Applies the value live; true when the edit ends (save then).</summary>
    private static bool DayField(string id, int value, float width, int min, int max, Action<int> set) {
        ImGui.SetNextItemWidth(width);
        if (ImGui.DragInt(id, ref value, 0.1f, min, max, "%d", ImGuiSliderFlags.AlwaysClamp))
            set(value);
        return ImGui.IsItemDeactivatedAfterEdit();
    }
}
