using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;

namespace Trancity
{
    internal static partial class CityPackage
    {
        private sealed class ResourcePlan
        {
            private readonly Dictionary<string, bool> folders = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            private readonly Dictionary<string, bool> names = new Dictionary<string, bool>();
            private readonly Dictionary<string, string> vehicles = new Dictionary<string, string>();
            private readonly Dictionary<string, string> types = new Dictionary<string, string>();
            private readonly Dictionary<string, List<string>> dependencies = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            private readonly PackageIndex index;
            private readonly string data;

            internal ResourcePlan(PackageIndex index, string xml, string data)
            {
                this.index = index;
                this.data = Path.GetFullPath(data).TrimEnd('\\');
                var doc = new XmlDocument { XmlResolver = null };
                doc.Load(xml);
                foreach (XmlNode n in doc.SelectNodes("/City/Rails/*/name|/City/Roads/*/name"))
                    names["Splines/" + n.InnerText] = true;
                foreach (XmlNode n in doc.SelectNodes("/City/Objects/*/filename|//model"))
                    names["Objects/" + n.InnerText] = true;
                if (doc.SelectSingleNode("/City/Signals/*/elements/*[not(model)]") != null)
                    folders[@"Objects\Signal_control"] = true;
                bool arrows = doc.SelectSingleNode("//svetofors/*[arrow_green>0 or arrow_red>0 or arrow_yellow>0]") != null;
                Scan("Objects", "object.xml", "/Trancity/Object", arrows);
                Scan("Splines", "spline.xml", "/Trancity/Spline", false);
                Scan("Transport", "model.xml", "/Trancity/Model/*", false);
                foreach (XmlNode route in doc.SelectNodes("/City/Routes/*"))
                {
                    string mode = route["type"]?.InnerText;
                    string kind = mode == "0" ? "tramway" : mode == "1" ? "trolleybus" : "bus";
                    foreach (XmlNode order in route.SelectNodes("Narads/*"))
                    {
                        index.Advance(0);
                        string name = order["transport"]?.InnerText;
                        string folder;
                        if (!string.IsNullOrEmpty(name) && vehicles.TryGetValue(kind + "/" + name, out folder))
                            Include(folder);
                        else
                        {
                            // World выбирает случайную модель и при неизвестном имени.
                            foreach (var pair in types) if (pair.Value == kind) Include(pair.Key);
                            break;
                        }
                    }
                }
            }

            private void Include(string folder)
            {
                if (folders.ContainsKey(folder)) return;
                folders[folder] = true;
                List<string> refs;
                if (dependencies.TryGetValue(folder, out refs))
                    foreach (string dependency in refs) Include(dependency);
            }

            private void Scan(string category, string descriptor, string xpath, bool arrows)
            {
                string root = Path.Combine(data, category);
                if (!Directory.Exists(root)) return;
                CheckFolder(root);
                var selected = new List<string>();
                foreach (string directory in Directory.GetDirectories(root))
                {
                    index.Advance(0);
                    CheckFolder(directory);
                    string file = Path.Combine(directory, descriptor);
                    if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) continue;
                    var doc = new XmlDocument { XmlResolver = null };
                    try { using (var reader = XmlReader.Create(file, new XmlReaderSettings { ProhibitDtd = true })) doc.Load(reader); }
                    catch (XmlException ex) { Engine.Logger.Log("SaveZIP", file + " " + ex.Message); continue; }
                    var node = doc.SelectSingleNode(xpath);
                    string name = node?["name"]?.InnerText;
                    if (string.IsNullOrEmpty(name)) continue;
                    string key = category + "\\" + Path.GetFileName(directory);
                    if (category == "Transport")
                    {
                        string kind = node.LocalName.ToLowerInvariant();
                        types[key] = kind;
                        if (!vehicles.ContainsKey(kind + "/" + name)) vehicles.Add(kind + "/" + name, key);
                    }
                    else if (names.ContainsKey(category + "/" + name) ||
                        (arrows && Path.GetFileName(directory).Equals("Tr_light_arrow", StringComparison.OrdinalIgnoreCase)))
                        selected.Add(key);
                    // Модели могут разделять каталог ресурсов через <dir>..\Stop1\</dir>.
                    foreach (XmlNode dir in doc.SelectNodes("//dir"))
                    {
                        string value = dir.InnerText.Replace('/', '\\');
                        if (!value.Contains("..") || Path.IsPathRooted(value)) continue;
                        string path = Path.GetFullPath(Path.Combine(directory, value));
                        if (!Inside(path, root)) continue;
                        string other = category + "\\" + path.Substring(root.Length + 1).Split('\\')[0];
                        if (!dependencies.ContainsKey(key)) dependencies[key] = new List<string>();
                        dependencies[key].Add(other);
                    }
                }
                foreach (string key in selected) Include(key);
            }

            internal bool Needed(string parent, string name, bool directory)
            {
                if (parent == "Data")
                {
                    if (!directory)
                    {
                        switch (name.ToLowerInvariant())
                        {
                            case "box.x": case "ground.x": case "ground.png": case "wire.x":
                            case "order.x": case "order.png": case "buttons_background.png":
                            case "menu_background.png": case "progress_color.bmp": case "splash.png":
                                return true;
                            default: return false;
                        }
                    }
                    return name.Equals("Objects", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Splines", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Transport", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("Localization", StringComparison.OrdinalIgnoreCase);
                }
                if (parent.Equals("Data/Localization", StringComparison.OrdinalIgnoreCase))
                    return !directory && name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase);
                if (parent.Equals("Data/Objects", StringComparison.OrdinalIgnoreCase) ||
                    parent.Equals("Data/Transport", StringComparison.OrdinalIgnoreCase) ||
                    parent.Equals("Data/Splines", StringComparison.OrdinalIgnoreCase))
                    return directory && folders.ContainsKey(parent.Substring(5) + "\\" + name);
                return true;
            }

            internal void AddSky()
            {
                string root = Path.Combine(data, "Skybox");
                if (!Directory.Exists(root)) return;
                CheckFolder(root);
                foreach (string sub in Directory.GetDirectories(root)) CheckFolder(sub);
                var skies = SkyBox.EnumerateSkyboxes();
                if (skies.Length == 0) return;
                var sky = skies[0];
                foreach (var item in skies)
                    if (string.Equals(item.Value, SkyBox.SelectedFx, StringComparison.OrdinalIgnoreCase)) { sky = item; break; }
                foreach (string file in new[] { sky.FxPath, sky.TexPath })
                {
                    if (string.IsNullOrEmpty(file) || !Inside(file, data) || !File.Exists(file)) continue;
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) throw new IOException(file);
                    index.Files.Add(new KeyValuePair<string, string>(file, "Data/" + file.Substring(data.Length + 1).Replace('\\', '/')));
                    index.Total += new FileInfo(file).Length;
                }
            }
        }
    }
}