using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Blissful
{
    public partial class BlissfulWindow
    {
        private void DrawPausedOverlay()
        {
            try
            {
                ImGui.Spacing();
                ImGui.Spacing();

                ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.08f, 0.05f, 0.12f, 1.0f));
                ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(0.5f, 0.2f, 0.6f, 0.8f));

                bool childOpen = ImGui.BeginChild("PausedBox", new Vector2(360, 175), true);
                if (childOpen)
                {
                    ImGui.TextColored(new Vector4(0.9f, 0.2f, 0.2f, 1.0f), "Session Paused");
                    ImGui.Spacing();

                    if (recoveredFromCrash)
                    {
                        ImGui.TextColored(new Vector4(0.95f, 0.75f, 0.25f, 1.0f), "Recovered from an unexpected shutdown or reload.");
                        ImGui.Spacing();
                    }

                    ImGui.TextWrapped("Blissful Bounty still has a live session. Continue Session to resume trades.");
                    ImGui.Spacing();
                    ImGui.Spacing();

                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.1f, 0.5f, 0.2f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.15f, 0.65f, 0.25f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.08f, 0.4f, 0.15f, 1.0f));
                    if (ImGui.Button("Continue Session", new Vector2(140, 30)))
                    {
                        isPaused = false;
                        recoveredFromCrash = false;
                        log.Information("Session resumed.");
                    }
                    ImGui.PopStyleColor(3);

                    ImGui.SameLine();

                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.9f, 0.2f, 0.25f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1.0f, 0.25f, 0.3f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.75f, 0.15f, 0.2f, 1.0f));
                    if (ImGui.Button("Stop Session", new Vector2(130, 30)))
                    {
                        showStopConfirmation = true;
                    }
                    ImGui.PopStyleColor(3);
                }

                ImGui.EndChild();
                ImGui.PopStyleColor(2);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Error in DrawPausedOverlay");
            }
        }

        private void DrawStopConfirmationOverlay()
        {
            try
            {
                ImGui.Spacing();
                ImGui.Spacing();

                ImGui.PushStyleColor(ImGuiCol.ChildBg, new Vector4(0.12f, 0.05f, 0.05f, 1.0f));
                ImGui.PushStyleColor(ImGuiCol.Border, new Vector4(0.8f, 0.2f, 0.2f, 0.8f));

                bool childOpen = ImGui.BeginChild("StopConfirmBox", new Vector2(350, 150), true);
                if (childOpen)
                {
                    ImGui.TextColored(new Vector4(0.9f, 0.4f, 0.2f, 1.0f), "Stop Session");
                    ImGui.Spacing();

                    ImGui.TextWrapped("Are you sure you wish to wipe this session?");
                    ImGui.Spacing();
                    ImGui.Spacing();

                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.1f, 0.5f, 0.2f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.15f, 0.65f, 0.25f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.08f, 0.4f, 0.15f, 1.0f));
                    if (ImGui.Button("Continue", new Vector2(120, 30)))
                    {
                        showStopConfirmation = false;
                    }
                    ImGui.PopStyleColor(3);

                    ImGui.SameLine();

                    ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.9f, 0.2f, 0.25f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1.0f, 0.25f, 0.3f, 1.0f));
                    ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.75f, 0.15f, 0.2f, 1.0f));
                    if (ImGui.Button("Stop Session", new Vector2(130, 30)))
                    {
                        RecordCurrentSession();
                        ResetSessionState();
                        log.Information("Session recorded, stopped, and reset to start screen.");
                    }
                    ImGui.PopStyleColor(3);
                }

                ImGui.EndChild();
                ImGui.PopStyleColor(2);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Error in DrawStopConfirmationOverlay");
            }
        }

        private void ResetSessionState()
        {
            isSessionActive = false;
            isPaused = false;
            recoveredFromCrash = false;
            showStopConfirmation = false;
            isGameStarted = false;
            isPlayerSet = false;
            totalPot = 0;
            takenInTrades = 0;
            keptFromTrades = 0;
            playersPlayed = 0;
            currentRollIndex = 0;
            ticketsCount = GetDefaultTicketsCount();
            bountyRecords.Clear();
            currentGameRecord = null;
            DeleteActiveSessionBackup();
        }
    }
}