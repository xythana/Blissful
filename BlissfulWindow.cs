using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.Chat;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace Blissful
{
    public partial class BlissfulWindow : Window, IDisposable
    {
        private sealed class ActiveSessionSnapshot
        {
            public int CostPerRoll { get; set; }
            public int StartingPot { get; set; }
            public int MaxRolls { get; set; }
            public int WinningNumber { get; set; }
            public int TradesToPot { get; set; }
            public int TicketsCount { get; set; }
            public int TotalPot { get; set; }
            public int TakenInTrades { get; set; }
            public int KeptFromTrades { get; set; }
            public int PlayersPlayed { get; set; }
            public string TargetedPlayer { get; set; } = string.Empty;
            public bool IsPlayerSet { get; set; }
            public bool IsGameStarted { get; set; }
            public int CurrentRollIndex { get; set; }
            public List<BountyRecord> BountyRecords { get; set; } = new List<BountyRecord>();
            public int CurrentGameRecordIndex { get; set; } = -1;
        }

        private readonly IPluginLog log;
        private readonly IChatGui chatGui;
        private readonly IFramework framework;
        private readonly string configDirectory;
        private readonly object? targetManager;

        private readonly string sessionRecordsFilePath;
        private readonly string activeSessionBackupFilePath;

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true
        };

        private readonly Queue<string> outgoingChatQueue = new Queue<string>();
        private DateTime nextChatSendUtc = DateTime.MinValue;
        private static readonly TimeSpan ChatLineDelay = TimeSpan.FromMilliseconds(2200);

        private int costPerRoll = 50000;
        private int startingPot = 0;
        private int maxRolls = 10;
        private int winningNumber = 36;
        private int tradesToPot = 90;
        private int ticketsCount = 10;

        private bool isSessionActive = false;
        private bool isPaused = false;
        private bool recoveredFromCrash = false;
        private bool showStopConfirmation = false;
        private int totalPot = 0;
        private int takenInTrades = 0;
        private int keptFromTrades = 0;
        private int playersPlayed = 0;
        private string targetedPlayer = string.Empty;
        private bool isPlayerSet = false;

        private bool isGameStarted = false;
        private int currentRollIndex = 0;

        private readonly List<BountyRecord> bountyRecords = new List<BountyRecord>();
        private BountyRecord? currentGameRecord = null;

        public BlissfulWindow(
            IPluginLog log,
            IChatGui chatGui,
            IFramework framework,
            string configDirectory,
            object? targetManager = null) : base("Blissful Brews")
        {
            this.log = log;
            this.chatGui = chatGui;
            this.framework = framework;
            this.configDirectory = configDirectory;
            this.targetManager = targetManager;

            Directory.CreateDirectory(this.configDirectory);
            sessionRecordsFilePath = Path.Combine(this.configDirectory, "session-records.json");
            activeSessionBackupFilePath = Path.Combine(this.configDirectory, "active-session-backup.json");

            SizeConstraints = new WindowSizeConstraints
            {
                MinimumSize = new Vector2(320, 300),
                MaximumSize = new Vector2(1000, 1200)
            };

            LoadSessionRecordsFromDisk();
            RestoreActiveSessionFromDisk();
            InitializeRaffleState();

            chatGui.ChatMessage += OnChatMessage;
            framework.Update += OnFrameworkUpdate;
        }

        public void Dispose()
        {
            chatGui.ChatMessage -= OnChatMessage;
            framework.Update -= OnFrameworkUpdate;
        }

        private int GetDefaultTicketsCount() => Math.Max(1, Math.Min(10, maxRolls));

        private void ClearTargetPlayer()
        {
            isPlayerSet = false;
            targetedPlayer = string.Empty;
        }

        private void SaveActiveSessionBackup()
        {
            try
            {
                if (!isSessionActive)
                {
                    DeleteActiveSessionBackup();
                    return;
                }

                int recordIndex = currentGameRecord != null ? bountyRecords.IndexOf(currentGameRecord) : -1;
                var snapshot = new ActiveSessionSnapshot
                {
                    CostPerRoll = costPerRoll,
                    StartingPot = startingPot,
                    MaxRolls = maxRolls,
                    WinningNumber = winningNumber,
                    TradesToPot = tradesToPot,
                    TicketsCount = ticketsCount,
                    TotalPot = totalPot,
                    TakenInTrades = takenInTrades,
                    KeptFromTrades = keptFromTrades,
                    PlayersPlayed = playersPlayed,
                    TargetedPlayer = targetedPlayer,
                    IsPlayerSet = isPlayerSet,
                    IsGameStarted = isGameStarted,
                    CurrentRollIndex = currentRollIndex,
                    BountyRecords = bountyRecords,
                    CurrentGameRecordIndex = recordIndex
                };

                string json = JsonSerializer.Serialize(snapshot, JsonOptions);
                File.WriteAllText(activeSessionBackupFilePath, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to save active session backup.");
            }
        }

        private void DeleteActiveSessionBackup()
        {
            try
            {
                if (File.Exists(activeSessionBackupFilePath))
                {
                    File.Delete(activeSessionBackupFilePath);
                }
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to delete active session backup.");
            }
        }

        private void RestoreActiveSessionFromDisk()
        {
            try
            {
                if (!File.Exists(activeSessionBackupFilePath))
                {
                    return;
                }

                string json = File.ReadAllText(activeSessionBackupFilePath, Encoding.UTF8);
                ActiveSessionSnapshot? snapshot = JsonSerializer.Deserialize<ActiveSessionSnapshot>(json);
                if (snapshot == null)
                {
                    return;
                }

                costPerRoll = snapshot.CostPerRoll;
                startingPot = snapshot.StartingPot;
                maxRolls = Math.Max(1, snapshot.MaxRolls);
                winningNumber = snapshot.WinningNumber;
                tradesToPot = snapshot.TradesToPot;
                ticketsCount = Math.Max(1, Math.Min(snapshot.TicketsCount, maxRolls));
                totalPot = snapshot.TotalPot;
                takenInTrades = snapshot.TakenInTrades;
                keptFromTrades = snapshot.KeptFromTrades;
                playersPlayed = snapshot.PlayersPlayed;
                targetedPlayer = snapshot.TargetedPlayer ?? string.Empty;
                isPlayerSet = snapshot.IsPlayerSet && !string.IsNullOrWhiteSpace(targetedPlayer);
                isGameStarted = snapshot.IsGameStarted;
                currentRollIndex = snapshot.CurrentRollIndex;

                bountyRecords.Clear();
                if (snapshot.BountyRecords != null)
                {
                    bountyRecords.AddRange(snapshot.BountyRecords);
                }

                currentGameRecord =
                    snapshot.CurrentGameRecordIndex >= 0 && snapshot.CurrentGameRecordIndex < bountyRecords.Count
                        ? bountyRecords[snapshot.CurrentGameRecordIndex]
                        : null;

                isSessionActive = true;
                isPaused = true;
                recoveredFromCrash = true;
                showStopConfirmation = false;

                log.Warning($"Recovered active Blissful Bounty session from backup (Total Pot: {totalPot:N0} Gil, Players: {playersPlayed}). Session restored in Paused state.");
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to restore active session backup.");
            }
        }

        private void OnFrameworkUpdate(IFramework _)
        {
            if (outgoingChatQueue.Count == 0 || DateTime.UtcNow < nextChatSendUtc)
            {
                return;
            }

            string nextLine = outgoingChatQueue.Dequeue();
            SendChatLineImmediate(nextLine);
            nextChatSendUtc = DateTime.UtcNow + ChatLineDelay;
        }

        private void QueueShoutLines(IEnumerable<string> lines)
        {
            bool wasEmpty = outgoingChatQueue.Count == 0;

            foreach (string rawLine in lines)
            {
                string trimmed = rawLine.Trim();
                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    continue;
                }

                string formatted = trimmed.StartsWith("/", StringComparison.Ordinal)
                    ? trimmed
                    : "/sh " + trimmed;

                outgoingChatQueue.Enqueue(formatted);
            }

            if (wasEmpty && outgoingChatQueue.Count > 0)
            {
                nextChatSendUtc = DateTime.UtcNow;
            }
        }

        private unsafe void SendChatLineImmediate(string text)
        {
            try
            {
                var uiModule = UIModule.Instance();
                if (uiModule == null)
                {
                    log.Warning("UIModule was null; cannot send chat command.");
                    return;
                }

                byte[] bytes = Encoding.UTF8.GetBytes(text);
                var utf8String = Utf8String.FromSequence(bytes);

                try
                {
                    uiModule->ProcessChatBoxEntry(utf8String, nint.Zero, false);
                }
                finally
                {
                    utf8String->Dtor(true);
                }
            }
            catch (Exception ex)
            {
                log.Error(ex, $"Failed to send chat message: {text}");
            }
        }

        private void SetTargetPlayer(string name)
        {
            string cleaned = name.Trim();
            if (string.IsNullOrWhiteSpace(cleaned))
            {
                ClearTargetPlayer();
                SaveActiveSessionBackup();
                return;
            }

            targetedPlayer = cleaned;
            isPlayerSet = true;
            SaveActiveSessionBackup();
            log.Information($"Targeted player set to: {targetedPlayer}");
        }

        private bool TrySetTargetFromGameTarget()
        {
            try
            {
                if (targetManager == null) return false;

                PropertyInfo? targetProp = targetManager.GetType().GetProperty("Target");
                object? targetObj = targetProp?.GetValue(targetManager);
                if (targetObj == null) return false;

                PropertyInfo? nameProp = targetObj.GetType().GetProperty("Name");
                object? nameObj = nameProp?.GetValue(targetObj);
                string? targetName = nameObj?.ToString()?.Trim();

                if (string.IsNullOrWhiteSpace(targetName) && nameObj != null)
                {
                    PropertyInfo? textValueProp = nameObj.GetType().GetProperty("TextValue");
                    targetName = textValueProp?.GetValue(nameObj)?.ToString()?.Trim();
                }

                if (!string.IsNullOrWhiteSpace(targetName))
                {
                    SetTargetPlayer(targetName);
                    return true;
                }
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to read current target from TargetManager.");
            }

            return false;
        }

        private void OnChatMessage(IHandleableChatMessage message)
        {
            try
            {
                string senderStr = message.Sender?.TextValue ?? string.Empty;
                string messageStr = message.Message?.TextValue ?? string.Empty;
                ProcessChatRollLine(senderStr, messageStr);
                ProcessRaffleChatRollLine(senderStr, messageStr);
            }
            catch (Exception ex)
            {
                log.Error(ex, "Error processing incoming chat message in BlissfulWindow.");
            }
        }

        private void ProcessChatRollLine(string senderStr, string messageStr)
        {
            if (!isSessionActive || isPaused || !isGameStarted)
            {
                return;
            }

            if (!isPlayerSet || string.IsNullOrWhiteSpace(targetedPlayer))
            {
                return;
            }

            bool isSelfRollLine = Regex.IsMatch(messageStr, @"\byou\s+roll\s+(?:a\s+)?\d+", RegexOptions.IgnoreCase);
            string firstName = targetedPlayer.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            bool mentionsPlayer =
                messageStr.IndexOf(targetedPlayer, StringComparison.OrdinalIgnoreCase) >= 0 ||
                senderStr.IndexOf(targetedPlayer, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (!string.IsNullOrWhiteSpace(firstName) &&
                 messageStr.IndexOf(firstName, StringComparison.OrdinalIgnoreCase) >= 0);

            if (!isSelfRollLine && !mentionsPlayer)
            {
                return;
            }

            if (!isSelfRollLine &&
                !string.IsNullOrEmpty(senderStr) &&
                string.Equals(senderStr.Trim(), targetedPlayer.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (!TryParseDefaultRandomRoll(messageStr, out int rollValue))
            {
                return;
            }

            if (currentRollIndex < ticketsCount)
            {
                currentRollIndex++;
                bool isWinner = rollValue == winningNumber;

                string rollMsg = isWinner
                    ? "Roll " + currentRollIndex + ": " + rollValue + " (WINNER!)"
                    : "Roll " + currentRollIndex + ": " + rollValue;

                currentGameRecord?.Rolls.Add(rollMsg);

                if (isWinner)
                {
                    if (currentGameRecord != null)
                    {
                        currentGameRecord.HasWon = true;
                    }

                    log.Information($"WINNER! {targetedPlayer} hit the winning number {winningNumber} on roll {currentRollIndex}/{ticketsCount}. Ending game set.");
                    isGameStarted = false;
                    ticketsCount = GetDefaultTicketsCount();
                    currentGameRecord = null;
                    ClearTargetPlayer();
                    SaveActiveSessionBackup();
                    return;
                }

                log.Information($"Captured roll ({currentRollIndex}/{ticketsCount}) for {targetedPlayer}: {rollValue}");

                if (currentRollIndex >= ticketsCount)
                {
                    isGameStarted = false;
                    ticketsCount = GetDefaultTicketsCount();
                    currentGameRecord = null;
                    ClearTargetPlayer();
                    SaveActiveSessionBackup();
                    log.Information("All rolls gathered from chat. Game finished and player cleared.");
                }
                else
                {
                    SaveActiveSessionBackup();
                }
            }
        }

        private bool TryParseDefaultRandomRoll(string message, out int rollValue)
        {
            rollValue = 0;
            string lower = message.ToLowerInvariant();

            // Reject parameterized or range-based roll messages (e.g., "out of 100", "1-100", "/random 50").
            if (lower.Contains("out of") || lower.Contains("/") || Regex.IsMatch(lower, @"\d+\s*-\s*\d+"))
            {
                return false;
            }

            // Match self-roll ("you roll [a] <number>") or player roll ("<player> rolls [a] <number>").
            Match match = Regex.Match(lower, @"\b(?:you\s+roll\s+(?:a\s+)?|rolls\s+(?:a\s+)?)(\d+)");
            if (!match.Success)
            {
                return false;
            }

            return int.TryParse(match.Groups[1].Value, out rollValue);
        }

        public override void Draw()
        {
            try
            {
                if (ImGui.BeginTabBar("BlissfulTabBar"))
                {
                    DrawHomeTab();
                    DrawBountyTab();
                    DrawRaffleTab();
                    ImGui.EndTabBar();
                }
            }
            catch (Exception ex)
            {
                log.Error(ex, "Error drawing Blissful window");
            }
        }

        private void DrawHomeTab()
        {
            if (ImGui.BeginTabItem("Home"))
            {
                ImGui.Text("Welcome to Blissful Brews!");
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();
                ImGui.TextWrapped("Use /blissful to toggle this window.");
                ImGui.EndTabItem();
            }
        }
    }
}