using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace Blissful
{
    public partial class BlissfulWindow
    {
        private void DrawBountyTab()
        {
            if (ImGui.BeginTabItem("Blissful Bounty"))
            {
                ImGui.Text("Blissful Bounty Management");
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();

                if (ImGui.CollapsingHeader("Game", ImGuiTreeNodeFlags.DefaultOpen))
                {
                    ImGui.Indent();
                    ImGui.Spacing();

                    if (!isSessionActive)
                    {
                        DrawSessionSetup();
                    }
                    else if (showStopConfirmation)
                    {
                        DrawStopConfirmationOverlay();
                    }
                    else if (isPaused)
                    {
                        DrawPausedOverlay();
                    }
                    else
                    {
                        DrawActiveGameControls();
                    }

                    ImGui.Unindent();
                }

                DrawSessionsRecordSection();

                ImGui.EndTabItem();
            }
        }

        private void DrawSessionSetup()
        {
            ImGui.Text("Start a Session");
            ImGui.Spacing();

            ImGui.SetNextItemWidth(200);
            ImGui.InputInt("Cost Per Ticket/Roll (Gil)", ref costPerRoll);
            ImGui.SetNextItemWidth(200);
            ImGui.InputInt("Starting Pot (Gil)", ref startingPot);
            ImGui.SetNextItemWidth(200);
            ImGui.InputInt("Max Tickets/Rolls", ref maxRolls);
            ImGui.SetNextItemWidth(200);
            ImGui.InputInt("Winning Number", ref winningNumber);
            ImGui.SetNextItemWidth(200);
            ImGui.SliderInt("Trades to Pot (%)", ref tradesToPot, 0, 100, "%d%%");

            ImGui.Spacing();
            ImGui.Spacing();

            if (ImGui.Button("Start Session", new Vector2(150, 30)))
            {
                isSessionActive = true;
                isPaused = false;
                recoveredFromCrash = false;
                showStopConfirmation = false;
                isGameStarted = false;
                isPlayerSet = false;
                targetedPlayer = string.Empty;
                totalPot = startingPot;
                takenInTrades = 0;
                keptFromTrades = 0;
                playersPlayed = 0;
                ticketsCount = GetDefaultTicketsCount();
                bountyRecords.Clear();
                currentGameRecord = null;
                SaveActiveSessionBackup();
                log.Information("Blissful Bounty session started.");
            }
        }

        private void DrawActiveGameControls()
        {
            if (ImGui.Button("Pause Session"))
            {
                isPaused = true;
                log.Information("Session paused.");
            }
            ImGui.SameLine();

            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.9f, 0.2f, 0.25f, 1.0f));
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(1.0f, 0.25f, 0.3f, 1.0f));
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.75f, 0.15f, 0.2f, 1.0f));
            if (ImGui.Button("Stop Session"))
            {
                showStopConfirmation = true;
            }
            ImGui.PopStyleColor(3);

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.TextColored(new Vector4(0.9f, 0.4f, 0.5f, 1.0f), "Player");
            ImGui.Spacing();

            if (!isPlayerSet)
            {
                if (ImGui.Button("Set From Target", new Vector2(130, 25)))
                {
                    if (!TrySetTargetFromGameTarget())
                    {
                        log.Information("No active in-game target found when clicking Set From Target.");
                    }
                }
            }
            else
            {
                ImGui.TextColored(new Vector4(0.3f, 0.9f, 0.4f, 1.0f), targetedPlayer);
                ImGui.Spacing();

                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.6f, 0.15f, 0.2f, 1.0f));
                ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.7f, 0.2f, 0.25f, 1.0f));
                ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.5f, 0.1f, 0.15f, 1.0f));

                if (ImGui.Button("Un-set Player", new Vector2(120, 25)))
                {
                    isPlayerSet = false;
                    targetedPlayer = string.Empty;
                    SaveActiveSessionBackup();
                }

                ImGui.PopStyleColor(3);
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (!isGameStarted)
            {
                if (!isPlayerSet)
                {
                    ImGui.PushStyleVar(ImGuiStyleVar.Alpha, 0.5f);
                    ImGui.BeginDisabled(true);
                }

                ImGui.Text("Record Purchase");
                ImGui.Spacing();
                ImGui.TextColored(new Vector4(0.9f, 0.6f, 0.3f, 1.0f), "Enter tickets bought");
                ImGui.Spacing();

                ImGui.SetNextItemWidth(100);
                ImGui.InputInt("Tickets Bought", ref ticketsCount);
                ticketsCount = Math.Max(1, Math.Min(ticketsCount, maxRolls));

                int calculatedGil = ticketsCount * costPerRoll;
                ImGui.TextColored(new Vector4(0.4f, 0.9f, 0.4f, 1.0f), "Total Trade: " + calculatedGil.ToString("N0") + " Gil");

                if (!isPlayerSet)
                {
                    ImGui.TextWrapped("Target a player first to lock them in.");
                }

                ImGui.Spacing();

                if (ImGui.Button("Start Game", new Vector2(120, 25)))
                {
                    isGameStarted = true;
                    currentRollIndex = 0;

                    currentGameRecord = new BountyRecord
                    {
                        PlayerName = targetedPlayer,
                        Tickets = ticketsCount
                    };
                    bountyRecords.Add(currentGameRecord);

                    playersPlayed++;
                    takenInTrades += calculatedGil;

                    int addedToPot = (calculatedGil * tradesToPot) / 100;
                    keptFromTrades += (calculatedGil - addedToPot);
                    totalPot += addedToPot;

                    SaveActiveSessionBackup();
                    log.Information("Game started for " + targetedPlayer + ". Listening to chat for rolls...");
                }

                if (!isPlayerSet)
                {
                    ImGui.EndDisabled();
                    ImGui.PopStyleVar();
                }

                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();

                DrawStat("Total Pot:", totalPot.ToString("N0") + " Gil", new Vector4(0.9f, 0.9f, 0.2f, 1.0f));
                ImGui.SameLine();
                if (ImGui.SmallButton("Shout Pot"))
                {
                    AnnouncePotToShout();
                }

                DrawStat("Starting Pot:", startingPot.ToString("N0") + " Gil", new Vector4(0.9f, 0.9f, 0.2f, 1.0f));
                DrawStat("Taken in Trades:", takenInTrades.ToString("N0") + " Gil", new Vector4(0.9f, 0.9f, 0.2f, 1.0f));
                DrawStat("Kept from Trades:", keptFromTrades.ToString("N0") + " Gil", new Vector4(0.9f, 0.9f, 0.2f, 1.0f));
                DrawStat("Players Played:", playersPlayed.ToString(), new Vector4(0.9f, 0.3f, 0.9f, 1.0f));
            }
            else
            {
                ImGui.TextColored(new Vector4(0.2f, 0.9f, 0.8f, 1.0f), "Listening for Rolls (" + currentRollIndex + "/" + ticketsCount + ")...");
                ImGui.Spacing();
                ImGui.TextWrapped("Waiting for " + targetedPlayer + " to roll in chat...");
                ImGui.Spacing();

                if (ImGui.Button("Cancel Game", new Vector2(120, 25)))
                {
                    isGameStarted = false;
                    ticketsCount = GetDefaultTicketsCount();
                    if (currentGameRecord != null)
                    {
                        bountyRecords.Remove(currentGameRecord);
                        currentGameRecord = null;
                    }
                    SaveActiveSessionBackup();
                    log.Information("Game cancelled.");
                }
            }

            if (bountyRecords.Count > 0)
            {
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();
                ImGui.TextColored(new Vector4(0.9f, 0.8f, 0.4f, 1.0f), "Rolls");
                ImGui.Spacing();

                if (ImGui.BeginTable("RollsLedgerTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg))
                {
                    ImGui.TableSetupColumn("Player Name", ImGuiTableColumnFlags.WidthStretch);
                    ImGui.TableSetupColumn("Tickets", ImGuiTableColumnFlags.WidthFixed, 60);
                    ImGui.TableSetupColumn("Rolls", ImGuiTableColumnFlags.WidthStretch);
                    ImGui.TableHeadersRow();

                    foreach (var record in bountyRecords)
                    {
                        ImGui.TableNextRow();

                        ImGui.TableSetColumnIndex(0);
                        if (record.HasWon)
                        {
                            ImGui.TextColored(new Vector4(0.2f, 1.0f, 0.4f, 1.0f), record.PlayerName + " (WINNER!)");
                        }
                        else
                        {
                            ImGui.Text(record.PlayerName);
                        }

                        ImGui.TableSetColumnIndex(1);
                        ImGui.Text(record.Tickets.ToString());

                        ImGui.TableSetColumnIndex(2);
                        ImGui.Text(record.Rolls.Count > 0 ? record.Rolls[record.Rolls.Count - 1] : "Waiting...");
                    }

                    ImGui.EndTable();
                }
            }
        }

        private void AnnouncePotToShout()
        {
            if (outgoingChatQueue.Count > 0)
            {
                log.Information("Shout announcement is already sending.");
                return;
            }

            string formattedPot = totalPot.ToString("N0");
            string[] lines =
            {
                $"/sh ★ Blissful Bounty Current Pot: {formattedPot} Gil! ★",
                $"/sh Pay {costPerRoll:N0} Gil per ticket and /random to hit {winningNumber} to win the pot!"
            };

            QueueShoutLines(lines);
            log.Information($"Queued {lines.Length} shout lines for pot: {formattedPot} Gil");
        }

        private void DrawStat(string label, string value, Vector4 color)
        {
            ImGui.Text(label);
            ImGui.SameLine(200);
            ImGui.TextColored(color, value);
        }
    }
}