using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using RevitMCPSDK.API.Interfaces;
using revit_mcp_plugin.Utils;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace revit_mcp_plugin.Configuration
{
    public class ConfigurationManager
    {
        private readonly ILogger _logger;
        private readonly string _configPath;

        public FrameworkConfig Config { get; private set; }

        public ConfigurationManager(ILogger logger)
        {
            _logger = logger;

            // Configuration file path.
            _configPath = PathManager.GetCommandRegistryFilePath();
        }

        /// <summary>
        /// <para>Loads configuration from a JSON file.</para>
        /// </summary>
        public void LoadConfiguration()
        {
            try
            {
                EnsureCommandRegistry();

                string json = File.ReadAllText(_configPath);
                Config = JsonConvert.DeserializeObject<FrameworkConfig>(json) ?? new FrameworkConfig();
                if (Config.Commands == null) Config.Commands = new List<CommandConfig>();
                _logger.Info("Configuration file loaded: {0}", _configPath);
            }
            catch (Exception ex)
            {
                _logger.Error("Failed to load configuration file: {0}", ex.Message);
            }

            // Record the load time.
            _lastConfigLoadTime = DateTime.Now;
        }

        private void EnsureCommandRegistry()
        {
            string commandsDirectory = PathManager.GetCommandsDirectoryPath();
            Dictionary<string, JObject> existingByName = new Dictionary<string, JObject>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(_configPath))
            {
                try
                {
                    var existing = JObject.Parse(File.ReadAllText(_configPath));
                    var existingCommands = existing["commands"] as JArray;
                    if (existingCommands != null)
                    {
                        foreach (var item in existingCommands.OfType<JObject>())
                        {
                            string name = (string)GetProperty(item, "commandName");
                            if (!string.IsNullOrWhiteSpace(name) && !existingByName.ContainsKey(name))
                                existingByName[name] = item;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warning("Could not parse existing command registry: {0}", ex.Message);
                }
            }

            JArray mergedCommands = new JArray();
            foreach (string setDirectory in Directory.Exists(commandsDirectory)
                ? Directory.GetDirectories(commandsDirectory)
                : Array.Empty<string>())
            {
                string commandJsonPath = Path.Combine(setDirectory, "command.json");
                if (!File.Exists(commandJsonPath)) continue;

                try
                {
                    JObject setJson = JObject.Parse(File.ReadAllText(commandJsonPath));
                    string setName = (string)GetProperty(setJson, "name") ?? Path.GetFileName(setDirectory);
                    JArray commands = setJson["commands"] as JArray;
                    JObject developer = setJson["developer"] as JObject;
                    if (commands == null) continue;

                    foreach (var item in commands.OfType<JObject>())
                    {
                        string commandName = (string)GetProperty(item, "commandName");
                        if (string.IsNullOrWhiteSpace(commandName)) continue;

                        string assemblyPath = (string)GetProperty(item, "assemblyPath") ?? "";
                        string dllBasePath = null;
                        List<string> supportedVersions = new List<string>();

                        foreach (string version in Directory.Exists(setDirectory)
                            ? Directory.GetDirectories(setDirectory).Select(Path.GetFileName)
                            : Array.Empty<string>())
                        {
                            if (!int.TryParse(version, out _)) continue;
                            string versionDirectory = Path.Combine(setDirectory, version);
                            string assemblyCandidate = string.IsNullOrWhiteSpace(assemblyPath)
                                ? (Directory.GetFiles(versionDirectory, "*.dll").Select(Path.GetFileName).FirstOrDefault())
                                : assemblyPath;
                            if (string.IsNullOrWhiteSpace(assemblyCandidate)) continue;

                            string resolvedAssembly = string.IsNullOrWhiteSpace(assemblyPath)
                                ? assemblyCandidate
                                : assemblyPath;
                            string dllPath = Path.Combine(versionDirectory, resolvedAssembly);
                            if (!File.Exists(dllPath)) continue;

                            supportedVersions.Add(version);
                            if (dllBasePath == null)
                            {
                                dllBasePath = string.IsNullOrWhiteSpace(assemblyPath)
                                    ? Path.Combine(setName, "{VERSION}", assemblyCandidate)
                                    : Path.Combine(setName, "{VERSION}", assemblyPath);
                            }
                        }

                        if (dllBasePath == null) continue;

                        JObject existingItem;
                        JObject merged = existingByName.TryGetValue(commandName, out existingItem)
                            ? (JObject)existingItem.DeepClone()
                            : new JObject();
                        merged["commandName"] = commandName;
                        merged["assemblyPath"] = dllBasePath;
                        bool enabled = true;
                        if (existingByName.ContainsKey(commandName))
                        {
                            JToken enabledToken = GetProperty(merged, "enabled");
                            if (enabledToken != null && enabledToken.Type == JTokenType.Boolean)
                                enabled = (bool)enabledToken;
                        }
                        merged["enabled"] = enabled;
                        merged["description"] = (string)GetProperty(item, "description") ?? (string)GetProperty(merged, "description") ?? "";
                        merged["supportedRevitVersions"] = JArray.FromObject(supportedVersions.ToArray());
                        if (merged["developer"] == null && developer != null) merged["developer"] = developer.DeepClone();
                        mergedCommands.Add(merged);
                    }
                }
                catch (Exception ex)
                {
                    _logger.Warning("Could not read command set at {0}: {1}", setDirectory, ex.Message);
                }
            }

            JObject registry = new JObject { ["commands"] = mergedCommands };
            string registryJson = JsonConvert.SerializeObject(registry, Formatting.Indented);
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath));
            File.WriteAllText(_configPath, registryJson);
        }

        private static JToken GetProperty(JObject item, string name)
        {
            JProperty property = item.Properties().FirstOrDefault(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            return property?.Value;
        }

        ///// <summary>
        ///  <para>Reload configuration.</para>
        ///// </summary>
        //public void RefreshConfiguration()
        //{
        //    LoadConfiguration();
        //    _logger.Info("Configuration has been reloaded.");
        //}

        //public bool HasConfigChanged()
        //{
        //    if (!File.Exists(_configPath))
        //        return false;

        //    DateTime lastWrite = File.GetLastWriteTime(_configPath);
        //    return lastWrite > _lastConfigLoadTime;
        //}

        private DateTime _lastConfigLoadTime;
    }
}
