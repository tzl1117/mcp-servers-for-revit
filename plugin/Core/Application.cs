using System;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI.Events;



namespace revit_mcp_plugin.Core
{
    public class Application : IExternalApplication
    {
        private bool _listenerInitialized;

        public Result OnStartup(UIControlledApplication application)
        {
            RibbonPanel mcpPanel = application.CreateRibbonPanel("OpenAtelier MCP");

            PushButtonData switchButton = new PushButtonData(
                "ID_EXCMD_TOGGLE_REVIT_MCP",
                "MCP\r\nSwitch",
                Assembly.GetExecutingAssembly().Location,
                "revit_mcp_plugin.Core.MCPServiceConnection");
            switchButton.ToolTip = "Start or stop the local Revit MCP listener";
            switchButton.Image = new BitmapImage(new Uri("/RevitMCPPlugin;component/Core/Ressources/icon-16.png", UriKind.RelativeOrAbsolute));
            switchButton.LargeImage = new BitmapImage(new Uri("/RevitMCPPlugin;component/Core/Ressources/icon-32.png", UriKind.RelativeOrAbsolute));
            mcpPanel.AddItem(switchButton);

            PushButtonData settingsButton = new PushButtonData(
                "ID_EXCMD_MCP_SETTINGS",
                "Tool\r\nSettings",
                Assembly.GetExecutingAssembly().Location,
                "revit_mcp_plugin.Core.Settings");
            settingsButton.ToolTip = "Choose which MCP commands are registered";
            settingsButton.Image = new BitmapImage(new Uri("/RevitMCPPlugin;component/Core/Ressources/settings-16.png", UriKind.RelativeOrAbsolute));
            settingsButton.LargeImage = new BitmapImage(new Uri("/RevitMCPPlugin;component/Core/Ressources/settings-32.png", UriKind.RelativeOrAbsolute));
            mcpPanel.AddItem(settingsButton);

            application.ViewActivated += OnViewActivated;
            return Result.Succeeded;
        }

        private void OnViewActivated(object sender, ViewActivatedEventArgs args)
        {
            if (_listenerInitialized) return;

            try
            {
                SocketService service = SocketService.Instance;
                args.Document.Application.ExecuteCommand(uiApp =>
                {
                    service.Initialize(uiApp);
                    service.Start();
                    _listenerInitialized = true;
                    ((UIControlledApplication)sender).ViewActivated -= OnViewActivated;
                });
            }
            catch (Exception ex)
            {
                TaskDialog.Show("revitMCP", "OpenAtelier could not start the local MCP listener:\n" + ex.Message);
            }
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            try
            {
                if (SocketService.Instance.IsRunning)
                {
                    SocketService.Instance.Stop();
                }
            }
            catch { }

            return Result.Succeeded;
        }
    }
}
