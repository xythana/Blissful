using System;
using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace Blissful
{
    public sealed class BlissfulPlugin : IDalamudPlugin
    {
        public string Name => "Blissful Brews";
        private const string CommandName = "/blissful";

        private readonly IDalamudPluginInterface pluginInterface;
        private readonly ICommandManager commandManager;
        private readonly IFramework framework;
        private readonly WindowSystem windowSystem;
        private readonly BlissfulWindow mainWindow;
        private readonly IPluginLog log;
        private readonly IChatGui chatGui;
        private readonly ITargetManager targetManager;

        public BlissfulPlugin(
            IDalamudPluginInterface pluginInterface,
            ICommandManager commandManager,
            IPluginLog log,
            IChatGui chatGui,
            IFramework framework,
            ITargetManager targetManager)
        {
            this.pluginInterface = pluginInterface;
            this.commandManager = commandManager;
            this.log = log;
            this.chatGui = chatGui;
            this.framework = framework;
            this.targetManager = targetManager;

            string configDirectory = pluginInterface.GetPluginConfigDirectory();
            windowSystem = new WindowSystem("Blissful");
            mainWindow = new BlissfulWindow(log, chatGui, framework, configDirectory, targetManager);
            windowSystem.AddWindow(mainWindow);

            commandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
            {
                HelpMessage = "Toggles the Blissful Brews main interface window."
            });

            pluginInterface.UiBuilder.Draw += DrawUI;
            pluginInterface.UiBuilder.OpenConfigUi += ToggleUI;
            pluginInterface.UiBuilder.OpenMainUi += ToggleUI;
        }

        private void OnCommand(string command, string args) => ToggleUI();

        private void ToggleUI()
        {
            try
            {
                mainWindow.Toggle();
            }
            catch (Exception ex)
            {
                log.Error(ex, "Failed to toggle Blissful Brews window.");
            }
        }

        private void DrawUI()
        {
            try
            {
                windowSystem.Draw();
            }
            catch (Exception ex)
            {
                log.Error(ex, "Error during Blissful Brews UI draw.");
            }
        }

        public void Dispose()
        {
            try
            {
                pluginInterface.UiBuilder.Draw -= DrawUI;
                pluginInterface.UiBuilder.OpenConfigUi -= ToggleUI;
                pluginInterface.UiBuilder.OpenMainUi -= ToggleUI;
                commandManager.RemoveHandler(CommandName);
                windowSystem.RemoveAllWindows();
                mainWindow.Dispose();
            }
            catch (Exception ex)
            {
                log.Error(ex, "Error during Blissful Brews plugin disposal.");
            }
        }
    }
}