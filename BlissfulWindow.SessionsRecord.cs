using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;

namespace Blissful
{
    public partial class BlissfulWindow
    {
        private readonly List<SessionRecord> sessionRecords = new List<SessionRecord>();
        private string lastCopiedSessionMessage = string.Empty;

        private void LoadSessionRecordsFromDisk()
        {
            try
            {
                if (!File.Exists(sessionRecordsFilePath))
                {
                    return;
                }

                string json = File.ReadAllText(sessionRecordsFilePath, Encoding.UTF8);
                List<SessionRecord>? loaded = JsonSerializer.Deserialize<List<SessionRecord>>(json);
                if (loaded != null)
                {
                    sessionRecords.Clear();
                    sessionRecords.AddRange(loaded);
                }
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to load saved Session Records from disk.");
            }
        }

        private void SaveSessionRecordsToDisk()
        {
            try
            {
                string json = JsonSerializer.Serialize(sessionRecords, JsonOptions);
                File.WriteAllText(sessionRecordsFilePath, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to save Session Records to disk.");
            }
        }

        private void DrawSessionsRecordSection()
        {
            ImGui.Spacing();

            if (ImGui.CollapsingHeader("Session Records", ImGuiTreeNodeFlags.DefaultOpen))
            {
                ImGui.Indent();
                ImGui.Spacing();

                DrawSessionsRecord();

                ImGui.Unindent();
            }
        }

        private void RecordCurrentSession()
        {
            sessionRecords.Add(new SessionRecord
            {
                TotalPot = totalPot,
                StartingPot = startingPot,
                TakenInTrades = takenInTrades,
                KeptFromTrades = keptFromTrades,
                PlayersPlayed = playersPlayed
            });

            SaveSessionRecordsToDisk();
            log.Information($"Recorded session snapshot: Total Pot={totalPot:N0}, Starting Pot={startingPot:N0}, Taken in Trades={takenInTrades:N0}, Kept from Trades={keptFromTrades:N0}, Players Played={playersPlayed}.");
        }

        private void CopySessionRecordRow(SessionRecord record)
        {
            try
            {
                string formattedTime = record.RecordedAt.ToString("yyyy-MM-dd HH:mm:ss");
                string rowText = $"{formattedTime}\t{record.TotalPot}\t{record.StartingPot}\t{record.TakenInTrades}\t{record.KeptFromTrades}\t{record.PlayersPlayed}";
                ImGui.SetClipboardText(rowText);

                lastCopiedSessionMessage = $"Copied session from {record.RecordedAt:yyyy-MM-dd HH:mm}";
                log.Information($"Copied session record to clipboard: {rowText}");
            }
            catch (Exception ex)
            {
                lastCopiedSessionMessage = "Clipboard copy failed—check Dalamud log.";
                log.Error(ex, "Failed to copy session record to clipboard.");
            }
        }

        private void DeleteSessionRecordRow(int index)
        {
            if (index < 0 || index >= sessionRecords.Count)
            {
                return;
            }

            SessionRecord removed = sessionRecords[index];
            sessionRecords.RemoveAt(index);
            SaveSessionRecordsToDisk();

            lastCopiedSessionMessage = $"Deleted session from {removed.RecordedAt:yyyy-MM-dd HH:mm}";
            log.Information($"Deleted session record from {removed.RecordedAt:yyyy-MM-dd HH:mm:ss}.");
        }

        private void DrawSessionsRecord()
        {
            if (sessionRecords.Count == 0)
            {
                ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1.0f), "No recorded sessions yet. Stop a session to record its stats here.");
                return;
            }

            if (!string.IsNullOrEmpty(lastCopiedSessionMessage))
            {
                ImGui.TextColored(new Vector4(0.4f, 0.9f, 0.6f, 1.0f), lastCopiedSessionMessage);
                ImGui.Spacing();
            }

            bool isCtrlHeld = ImGui.GetIO().KeyCtrl;

            if (ImGui.BeginTable("SessionsRecordTable", 8, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollX))
            {
                ImGui.TableSetupColumn("##Copy", ImGuiTableColumnFlags.WidthFixed, 36);
                ImGui.TableSetupColumn("Recorded", ImGuiTableColumnFlags.WidthFixed, 135);
                ImGui.TableSetupColumn("Total Pot", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Starting Pot", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Taken in Trades", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Kept from Trades", ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn("Players Played", ImGuiTableColumnFlags.WidthFixed, 105);
                ImGui.TableSetupColumn("##Delete", ImGuiTableColumnFlags.WidthFixed, 36);
                ImGui.TableHeadersRow();

                for (int i = sessionRecords.Count - 1; i >= 0; i--)
                {
                    SessionRecord record = sessionRecords[i];
                    ImGui.TableNextRow();

                    ImGui.TableSetColumnIndex(0);
                    ImGui.PushID($"copy_{i}");
                    if (ImGuiComponents.IconButton(FontAwesomeIcon.Copy))
                    {
                        CopySessionRecordRow(record);
                    }
                    ImGui.PopID();
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetTooltip("Copy session stats");
                    }

                    ImGui.TableSetColumnIndex(1);
                    ImGui.Text(record.RecordedAt.ToString("yyyy-MM-dd HH:mm"));

                    ImGui.TableSetColumnIndex(2);
                    ImGui.TextColored(new Vector4(0.9f, 0.9f, 0.2f, 1.0f), record.TotalPot.ToString("N0") + " Gil");

                    ImGui.TableSetColumnIndex(3);
                    ImGui.Text(record.StartingPot.ToString("N0") + " Gil");

                    ImGui.TableSetColumnIndex(4);
                    ImGui.Text(record.TakenInTrades.ToString("N0") + " Gil");

                    ImGui.TableSetColumnIndex(5);
                    ImGui.Text(record.KeptFromTrades.ToString("N0") + " Gil");

                    ImGui.TableSetColumnIndex(6);
                    ImGui.Text(record.PlayersPlayed.ToString());

                    ImGui.TableSetColumnIndex(7);
                    ImGui.PushID($"delete_{i}");
                    ImGui.PushStyleVar(ImGuiStyleVar.Alpha, isCtrlHeld ? 1.0f : 0.35f);
                    bool deleteClicked = ImGuiComponents.IconButton(FontAwesomeIcon.Trash);
                    ImGui.PopStyleVar();
                    if (deleteClicked)
                    {
                        if (isCtrlHeld)
                        {
                            DeleteSessionRecordRow(i);
                            ImGui.PopID();
                            continue;
                        }

                        lastCopiedSessionMessage = "Hold Ctrl and click the bin icon to delete a session record.";
                    }
                    ImGui.PopID();
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetTooltip(isCtrlHeld ? "Click to delete session record" : "Hold Ctrl + Click to delete");
                    }
                }

                ImGui.EndTable();
            }
        }
    }
}