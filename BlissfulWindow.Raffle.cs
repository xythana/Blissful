using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;

namespace Blissful
{
    public partial class BlissfulWindow
    {
        private enum RaffleRollTarget
        {
            None,
            Winner,
            RunnerUp
        }

        private sealed class RaffleTicketEntry
        {
            public string PlayerName { get; set; } = string.Empty;
            public int StartTicket { get; set; }
            public int EndTicket { get; set; }
            public int TicketCount => Math.Max(0, EndTicket - StartTicket + 1);
        }

        private sealed class RaffleStateSnapshot
        {
            public int StartingPot { get; set; }
            public int TicketPrice { get; set; }
            public bool IsRaffleSessionStarted { get; set; }
            public List<RaffleTicketEntry> Entries { get; set; } = new List<RaffleTicketEntry>();
            public int? WinningRoll { get; set; }
            public int? RunnerUpRoll { get; set; }
            public string? WinnerName { get; set; }
            public string? RunnerUpName { get; set; }
        }

        private static readonly Vector4 RaffleGilColor = new Vector4(0.86f, 0.80f, 0.14f, 1.0f);
        private static readonly Vector4 RaffleCountColor = new Vector4(0.74f, 0.16f, 0.74f, 1.0f);
        private static readonly Vector4 RaffleLabelColor = new Vector4(0.95f, 0.95f, 0.95f, 1.0f);

        private string raffleStateFilePath = string.Empty;

        private int raffleStartingPot = 100000;
        private int raffleTicketPrice = 50000;
        private bool isRaffleSessionStarted = false;

        private string raffleSelectedPlayer = string.Empty;
        private bool isRafflePlayerSet = false;
        private int raffleBuyQuantity = 1;
        private int manualWinningRollInput = 1;
        private int manualRunnerUpRollInput = 1;
        private RaffleRollTarget pendingRaffleRollTarget = RaffleRollTarget.None;

        private readonly List<RaffleTicketEntry> raffleEntries = new List<RaffleTicketEntry>();
        private int? raffleWinningRoll = null;
        private int? raffleRunnerUpRoll = null;
        private string? raffleWinnerName = null;
        private string? raffleRunnerUpName = null;
        private string raffleStatusMessage = string.Empty;

        private void InitializeRaffleState()
        {
            raffleStateFilePath = Path.Combine(configDirectory, "raffle-state.json");
            LoadRaffleStateFromDisk();
        }

        private int TotalRaffleTicketsSold => raffleEntries.Count > 0 ? raffleEntries[^1].EndTicket : 0;

        private long TotalRafflePot =>
            Math.Max(0L, raffleStartingPot) + ((long)TotalRaffleTicketsSold * Math.Max(0L, raffleTicketPrice));

        private long MainWinnerPrize => (long)Math.Floor(TotalRafflePot * 0.80);

        private long RunnerUpPrize => (long)Math.Floor(TotalRafflePot * 0.10);

        private long CafeCutPrize => Math.Max(0L, TotalRafflePot - MainWinnerPrize - RunnerUpPrize);

        private long PendingPurchaseCost =>
            (long)Math.Max(1, raffleBuyQuantity) * Math.Max(0L, raffleTicketPrice);

        private int ClampRaffleTicketNumber(int value, int maxTicket)
        {
            if (value < 1) return 1;
            if (value > maxTicket) return maxTicket;
            return value;
        }

        private string FormatTicketRange(int startTicket, int endTicket)
        {
            return startTicket == endTicket ? "#" + startTicket : "#" + startTicket + "-#" + endTicket;
        }

        private string FormatGil(long amount)
        {
            return amount.ToString("N0") + " Gil";
        }

        private string? TryGetCurrentGameTargetName()
        {
            try
            {
                if (targetManager == null) return null;

                PropertyInfo? targetProp = targetManager.GetType().GetProperty("Target");
                object? targetObj = targetProp?.GetValue(targetManager);
                if (targetObj == null) return null;

                PropertyInfo? nameProp = targetObj.GetType().GetProperty("Name");
                object? nameObj = nameProp?.GetValue(targetObj);
                string? targetName = nameObj?.ToString()?.Trim();

                if (string.IsNullOrWhiteSpace(targetName) && nameObj != null)
                {
                    PropertyInfo? textValueProp = nameObj.GetType().GetProperty("TextValue");
                    targetName = textValueProp?.GetValue(nameObj)?.ToString()?.Trim();
                }

                return string.IsNullOrWhiteSpace(targetName) ? null : targetName;
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to read current target for Raffle tab.");
                return null;
            }
        }

        private void SetRafflePlayerFromTarget()
        {
            string? detectedName = TryGetCurrentGameTargetName();
            if (string.IsNullOrWhiteSpace(detectedName))
            {
                raffleStatusMessage = "Target a player in game before clicking Set From Target.";
                return;
            }

            raffleSelectedPlayer = detectedName;
            isRafflePlayerSet = true;
            raffleStatusMessage = "Raffle player set to: " + raffleSelectedPlayer;
        }

        private void UnsetRafflePlayer()
        {
            raffleSelectedPlayer = string.Empty;
            isRafflePlayerSet = false;
            raffleStatusMessage = "Player cleared.";
        }

        private void SaveRaffleStateToDisk()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(raffleStateFilePath)) return;

                var snapshot = new RaffleStateSnapshot
                {
                    StartingPot = raffleStartingPot,
                    TicketPrice = raffleTicketPrice,
                    IsRaffleSessionStarted = isRaffleSessionStarted,
                    Entries = raffleEntries,
                    WinningRoll = raffleWinningRoll,
                    RunnerUpRoll = raffleRunnerUpRoll,
                    WinnerName = raffleWinnerName,
                    RunnerUpName = raffleRunnerUpName
                };

                string json = JsonSerializer.Serialize(snapshot, JsonOptions);
                File.WriteAllText(raffleStateFilePath, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to save raffle state to disk.");
            }
        }

        private void LoadRaffleStateFromDisk()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(raffleStateFilePath) || !File.Exists(raffleStateFilePath)) return;

                string json = File.ReadAllText(raffleStateFilePath, Encoding.UTF8);
                RaffleStateSnapshot? snapshot = JsonSerializer.Deserialize<RaffleStateSnapshot>(json);
                if (snapshot == null) return;

                raffleStartingPot = Math.Max(0, snapshot.StartingPot);
                raffleTicketPrice = Math.Max(0, snapshot.TicketPrice);
                isRaffleSessionStarted = snapshot.IsRaffleSessionStarted;

                raffleEntries.Clear();
                if (snapshot.Entries != null) raffleEntries.AddRange(snapshot.Entries);

                raffleWinningRoll = snapshot.WinningRoll;
                raffleRunnerUpRoll = snapshot.RunnerUpRoll;
                raffleWinnerName = snapshot.WinnerName;
                raffleRunnerUpName = snapshot.RunnerUpName;

                if (TotalRaffleTicketsSold > 0)
                {
                    manualWinningRollInput = ClampRaffleTicketNumber(raffleWinningRoll ?? 1, TotalRaffleTicketsSold);
                    manualRunnerUpRollInput = ClampRaffleTicketNumber(raffleRunnerUpRoll ?? 1, TotalRaffleTicketsSold);
                }
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to load raffle state from disk.");
            }
        }

        private RaffleTicketEntry? FindTicketHolder(int ticketNumber)
        {
            return raffleEntries.FirstOrDefault(e => ticketNumber >= e.StartTicket && ticketNumber <= e.EndTicket);
        }

        private void StartRaffleSession()
        {
            raffleStartingPot = Math.Max(0, raffleStartingPot);
            raffleTicketPrice = Math.Max(0, raffleTicketPrice);
            isRaffleSessionStarted = true;
            raffleStatusMessage = "Raffle started with " + FormatGil(raffleStartingPot) + " pot and " + FormatGil(raffleTicketPrice) + " per ticket.";
            SaveRaffleStateToDisk();
        }

        private void AddRaffleTickets()
        {
            string cleanName = isRafflePlayerSet && !string.IsNullOrWhiteSpace(raffleSelectedPlayer)
                ? raffleSelectedPlayer.Trim()
                : (TryGetCurrentGameTargetName() ?? string.Empty);

            if (string.IsNullOrWhiteSpace(cleanName))
            {
                raffleStatusMessage = "Set a player from target before adding tickets.";
                return;
            }

            if (raffleBuyQuantity < 1)
            {
                raffleStatusMessage = "Ticket quantity must be at least 1.";
                return;
            }

            int startTicket = TotalRaffleTicketsSold + 1;
            int endTicket = startTicket + raffleBuyQuantity - 1;
            long totalCost = (long)raffleBuyQuantity * Math.Max(0L, raffleTicketPrice);

            raffleEntries.Add(new RaffleTicketEntry
            {
                PlayerName = cleanName,
                StartTicket = startTicket,
                EndTicket = endTicket
            });

            manualWinningRollInput = ClampRaffleTicketNumber(manualWinningRollInput, TotalRaffleTicketsSold);
            manualRunnerUpRollInput = ClampRaffleTicketNumber(manualRunnerUpRollInput, TotalRaffleTicketsSold);

            string ticketRangeLabel = FormatTicketRange(startTicket, endTicket);
            raffleStatusMessage = "Added " + raffleBuyQuantity + " ticket(s) (" + ticketRangeLabel + ") for " + cleanName + " (" + FormatGil(totalCost) + ").";
            UnsetRafflePlayer();
            raffleBuyQuantity = 1;
            SaveRaffleStateToDisk();
        }

        private void QueueRaffleRoll(RaffleRollTarget target)
        {
            int sold = TotalRaffleTicketsSold;
            if (sold <= 0)
            {
                raffleStatusMessage = "No tickets have been sold yet.";
                return;
            }

            pendingRaffleRollTarget = target;
            outgoingChatQueue.Enqueue("/random " + sold);

            string targetLabel = target == RaffleRollTarget.RunnerUp ? "runner-up" : "winner";
            raffleStatusMessage = "Queued /random " + sold + " for " + targetLabel + ". Waiting for your next roll...";
            SaveRaffleStateToDisk();
        }

        private void ApplyWinningRoll(int rollNumber)
        {
            int sold = TotalRaffleTicketsSold;
            if (sold <= 0 || rollNumber < 1 || rollNumber > sold)
            {
                raffleStatusMessage = "Roll " + rollNumber + " is out of range (1-" + sold + ").";
                return;
            }

            raffleWinningRoll = rollNumber;
            manualWinningRollInput = rollNumber;
            raffleWinnerName = FindTicketHolder(rollNumber)?.PlayerName ?? "Unassigned Ticket";
            raffleStatusMessage = "Main winner: Ticket #" + raffleWinningRoll.Value + " (" + raffleWinnerName + ") - " + FormatGil(MainWinnerPrize) + ".";
            SaveRaffleStateToDisk();
        }

        private void ApplyRunnerUpRoll(int rollNumber)
        {
            int sold = TotalRaffleTicketsSold;
            if (sold <= 0 || rollNumber < 1 || rollNumber > sold)
            {
                raffleStatusMessage = "Runner-up roll " + rollNumber + " is out of range (1-" + sold + ").";
                return;
            }

            raffleRunnerUpRoll = rollNumber;
            manualRunnerUpRollInput = rollNumber;
            raffleRunnerUpName = FindTicketHolder(rollNumber)?.PlayerName ?? "Unassigned Ticket";
            raffleStatusMessage = "Runner-up: Ticket #" + raffleRunnerUpRoll.Value + " (" + raffleRunnerUpName + ") - " + FormatGil(RunnerUpPrize) + ".";
            SaveRaffleStateToDisk();
        }

        private void ResetRaffleForNewEvent()
        {
            raffleEntries.Clear();
            raffleWinningRoll = null;
            raffleRunnerUpRoll = null;
            raffleWinnerName = null;
            raffleRunnerUpName = null;
            manualWinningRollInput = 1;
            manualRunnerUpRollInput = 1;
            isRaffleSessionStarted = false;
            pendingRaffleRollTarget = RaffleRollTarget.None;
            UnsetRafflePlayer();
            raffleStatusMessage = "Raffle reset. Configure starting pot and ticket price to start a new session.";
            SaveRaffleStateToDisk();
        }

        private void ProcessRaffleChatRollLine(string senderStr, string messageStr)
        {
            int sold = TotalRaffleTicketsSold;
            if (pendingRaffleRollTarget == RaffleRollTarget.None || sold <= 0) return;

            Match match = Regex.Match(
                messageStr,
                @"\b(?:you\s+roll\s+(?:a\s+)?|rolls\s+(?:a\s+)?)(\d+)\s*\(out\s+of\s+(\d+)\)",
                RegexOptions.IgnoreCase);

            if (!match.Success) return;
            if (!int.TryParse(match.Groups[1].Value, out int rolledValue)) return;
            if (!int.TryParse(match.Groups[2].Value, out int outOfValue)) return;
            if (outOfValue != sold) return;

            RaffleRollTarget target = pendingRaffleRollTarget;
            pendingRaffleRollTarget = RaffleRollTarget.None;

            if (target == RaffleRollTarget.Winner) ApplyWinningRoll(rolledValue);
            else if (target == RaffleRollTarget.RunnerUp) ApplyRunnerUpRoll(rolledValue);
        }

        private void DrawRaffleInfoRow(string label, string value, Vector4 valueColor, float valueColumnX = 165f)
        {
            ImGui.TextColored(RaffleLabelColor, label);
            ImGui.SameLine(valueColumnX);
            ImGui.TextColored(valueColor, value);
        }

        private void DrawRaffleTab()
        {
            if (!ImGui.BeginTabItem("Raffle")) return;

            if (ImGui.CollapsingHeader("Game", ImGuiTreeNodeFlags.DefaultOpen))
            {
                if (!isRaffleSessionStarted)
                {
                    ImGui.Text("Start a Session");
                    ImGui.Spacing();

                    ImGui.SetNextItemWidth(160);
                    if (ImGui.InputInt("Starting Pot (Gil)", ref raffleStartingPot, 10000, 100000))
                        raffleStartingPot = Math.Max(0, raffleStartingPot);

                    ImGui.SetNextItemWidth(160);
                    if (ImGui.InputInt("Ticket Price (Gil)", ref raffleTicketPrice, 10000, 50000))
                        raffleTicketPrice = Math.Max(0, raffleTicketPrice);

                    ImGui.Spacing();
                    if (ImGui.Button("Start Session")) StartRaffleSession();
                }
                else
                {
                    DrawRaffleInfoRow("Tickets Sold:", TotalRaffleTicketsSold.ToString("N0"), RaffleCountColor);
                    DrawRaffleInfoRow("Total Pot:", FormatGil(TotalRafflePot), RaffleGilColor);
                    DrawRaffleInfoRow("1st Place (80%):", FormatGil(MainWinnerPrize), RaffleGilColor);
                    DrawRaffleInfoRow("Runner-Up (10%):", FormatGil(RunnerUpPrize), RaffleGilColor);
                    DrawRaffleInfoRow("Cafe Cut (10%):", FormatGil(CafeCutPrize), RaffleGilColor);

                    ImGui.Spacing();
                    ImGui.Separator();
                    ImGui.Spacing();

                    ImGui.Text("Sell Tickets");
                    ImGui.Spacing();
                    ImGui.TextColored(new Vector4(0.86f, 0.42f, 0.48f, 1.0f), "Player");

                    if (!isRafflePlayerSet || string.IsNullOrWhiteSpace(raffleSelectedPlayer))
                    {
                        if (ImGui.Button("Set From Target")) SetRafflePlayerFromTarget();
                    }
                    else
                    {
                        ImGui.TextColored(new Vector4(0.26f, 0.78f, 0.34f, 1.0f), raffleSelectedPlayer);

                        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.62f, 0.14f, 0.18f, 1.0f));
                        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.76f, 0.18f, 0.22f, 1.0f));
                        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.50f, 0.11f, 0.14f, 1.0f));
                        if (ImGui.Button("Un-set Player")) UnsetRafflePlayer();
                        ImGui.PopStyleColor(3);
                    }

                    ImGui.Spacing();
                    ImGui.SetNextItemWidth(120);
                    if (ImGui.InputInt("Tickets to Buy", ref raffleBuyQuantity, 1, 5))
                        raffleBuyQuantity = Math.Max(1, raffleBuyQuantity);

                    ImGui.SameLine();
                    ImGui.Text("Cost:");
                    ImGui.SameLine();
                    ImGui.TextColored(RaffleGilColor, FormatGil(PendingPurchaseCost));

                    int nextStart = TotalRaffleTicketsSold + 1;
                    int nextEnd = nextStart + Math.Max(1, raffleBuyQuantity) - 1;
                    ImGui.TextDisabled("Assigned: " + FormatTicketRange(nextStart, nextEnd));

                    if (ImGui.Button("Add Tickets")) AddRaffleTickets();

                    ImGui.Spacing();
                    ImGui.Separator();
                    ImGui.Spacing();

                    if (ImGui.CollapsingHeader("Ticket Entries", ImGuiTreeNodeFlags.None))
                    {
                        if (ImGui.BeginTable("RaffleEntriesTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
                        {
                            ImGui.TableSetupColumn("Tickets");
                            ImGui.TableSetupColumn("Player");
                            ImGui.TableSetupColumn("Count");
                            ImGui.TableHeadersRow();

                            foreach (var entry in raffleEntries)
                            {
                                ImGui.TableNextRow();
                                ImGui.TableNextColumn();
                                ImGui.Text(FormatTicketRange(entry.StartTicket, entry.EndTicket));

                                ImGui.TableNextColumn();
                                ImGui.Text(entry.PlayerName);

                                ImGui.TableNextColumn();
                                ImGui.TextColored(RaffleCountColor, entry.TicketCount.ToString());
                            }

                            ImGui.EndTable();
                        }
                    }

                    ImGui.Spacing();
                    ImGui.Separator();
                    ImGui.Spacing();

                    if (ImGui.CollapsingHeader("Draw Winners", ImGuiTreeNodeFlags.None))
                    {
                        int sold = TotalRaffleTicketsSold;
                        if (sold > 0)
                        {
                            ImGui.SetNextItemWidth(120);
                            if (ImGui.InputInt("Winning Ticket #", ref manualWinningRollInput, 1, 5))
                                manualWinningRollInput = ClampRaffleTicketNumber(manualWinningRollInput, sold);

                            ImGui.SameLine();
                            if (ImGui.Button("Roll Winner")) QueueRaffleRoll(RaffleRollTarget.Winner);

                            ImGui.SetNextItemWidth(120);
                            if (ImGui.InputInt("Runner-Up Ticket #", ref manualRunnerUpRollInput, 1, 5))
                                manualRunnerUpRollInput = ClampRaffleTicketNumber(manualRunnerUpRollInput, sold);

                            ImGui.SameLine();
                            if (ImGui.Button("Roll Runner-Up")) QueueRaffleRoll(RaffleRollTarget.RunnerUp);
                        }
                        else
                        {
                            ImGui.TextDisabled("Sell tickets before rolling for winners.");
                        }

                        if (raffleWinningRoll.HasValue)
                        {
                            ImGui.Spacing();
                            string winnerSummary = "#" + raffleWinningRoll.Value + " - " + (raffleWinnerName ?? "N/A") + " (" + FormatGil(MainWinnerPrize) + ")";
                            DrawRaffleInfoRow("Winner:", winnerSummary, RaffleGilColor);
                        }

                        if (raffleRunnerUpRoll.HasValue)
                        {
                            string runnerUpSummary = "#" + raffleRunnerUpRoll.Value + " - " + (raffleRunnerUpName ?? "N/A") + " (" + FormatGil(RunnerUpPrize) + ")";
                            DrawRaffleInfoRow("Runner-Up:", runnerUpSummary, RaffleGilColor);
                        }
                    }

                    ImGui.Spacing();
                    if (ImGui.Button("New Raffle Event (Reset)"))
                    {
                        ImGui.OpenPopup("Confirm New Raffle Event");
                    }

                    bool isConfirmOpen = true;
                    if (ImGui.BeginPopupModal("Confirm New Raffle Event", ref isConfirmOpen, ImGuiWindowFlags.AlwaysAutoResize))
                    {
                        ImGui.Text("Are you sure you want to start a new raffle event?");
                        ImGui.TextDisabled("This will clear all sold tickets, entries, and winner results.");
                        ImGui.Spacing();

                        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.62f, 0.14f, 0.18f, 1.0f));
                        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.76f, 0.18f, 0.22f, 1.0f));
                        ImGui.PushStyleColor(ImGuiCol.ButtonActive, new Vector4(0.50f, 0.11f, 0.14f, 1.0f));
                        if (ImGui.Button("Yes, Reset Raffle"))
                        {
                            ResetRaffleForNewEvent();
                            ImGui.CloseCurrentPopup();
                        }
                        ImGui.PopStyleColor(3);

                        ImGui.SameLine();
                        if (ImGui.Button("Cancel")) ImGui.CloseCurrentPopup();

                        ImGui.EndPopup();
                    }
                }

                if (!string.IsNullOrWhiteSpace(raffleStatusMessage))
                {
                    ImGui.Spacing();
                    ImGui.TextWrapped(raffleStatusMessage);
                }
            }

            ImGui.EndTabItem();
        }
    }
}
