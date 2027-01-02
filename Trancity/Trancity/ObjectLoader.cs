using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Xml;
using Engine;

namespace Trancity
{
	public static class ObjectLoader
	{
		public static readonly List<ObjectModel>[] objects;

		static ObjectLoader()
		{
			objects = new List<ObjectModel>[4];
			for (int i = 0; i < objects.Length; i++) objects[i] = new List<ObjectModel>();
            Reload();
        }

        private static string loadedRoot;
        private static bool loadedEditorOnly;

        internal static void Reload()
        {
            // При первом обращении каталог уже прочитал статический конструктор.
            string root = CityPackage.Root ?? Application.StartupPath;
            if (loadedRoot == root && loadedEditorOnly == CityPackage.EditorOnly) return;
            loadedRoot = root;
            loadedEditorOnly = CityPackage.EditorOnly;
            foreach (var list in objects) list.Clear();
            string path = CityPackage.Data("Objects");
            if (!Directory.Exists(path)) return;
            XmlDocument xmlDocument = new XmlDocument { XmlResolver = null };
			string[] directories = Directory.GetDirectories(path);
			for (int j = 0; j < directories.Length; j++)
			{
				string text = directories[j] + "\\";
                if (Path.GetFileName(directories[j]).Equals("Signal_control", StringComparison.OrdinalIgnoreCase)) continue;
				try { xmlDocument.Load(text + "object.xml"); }
				catch { Logger.Log("ObjectLoader", "object.xml not found in directory " + text); continue; }

				XmlElement xmlElement = xmlDocument["Trancity"];
				if (xmlElement == null) continue;
				XmlElement xmlElement2 = xmlElement["Object"];
				if (xmlElement2 == null) continue;

				ObjectModel objectModel = new ObjectModel();
				try
				{
					objectModel.dir = text + xmlElement2["dir"].InnerText;
					objectModel.name = xmlElement2["name"].InnerText;
					objectModel.filename = xmlElement2["filename"].InnerText;
					objectModel.bsphere = LoadBSphere(xmlElement2["bounding_sphere"]);
					int num = (int)Xml.GetDouble(xmlElement2["type"]);
                    try
                    {
                        objectModel.args = new Dictionary<string, string>();
                        foreach (XmlNode childNode in xmlElement2["args"].ChildNodes)
                        {
                            // ★ ЗАЩИТА
                            if (childNode.NodeType == XmlNodeType.Element)
                                objectModel.args.Add(childNode.LocalName, childNode.InnerText);
                        }
                    }
                    catch { }

                    // Необязательная секция разметки текста — только для остановок,
                    // но парсим для всех, Stop сам решит, использовать ли.
                    objectModel.textLayout = ParseTextLayout(xmlElement2["text_layout"]);

					objects[num].Add(objectModel);
				}
				catch { Logger.Log("ObjectLoader", "Error in " + text + "object.xml"); }
			}
            Logger.Log("ObjectLoader", "Loaded: " + objects[0].Count + ", " + objects[1].Count + ", " + objects[2].Count + ", " + objects[3].Count);
        }

        private static ObjectModel.TextLayout ParseTextLayout(XmlNode node)
        {
            if (node == null) return null;
            var layout = new ObjectModel.TextLayout { loaded = true };

            var sn = node["stop_name"];
            if (sn != null)
            {
                layout.stopName = ParsePoint(sn);
                layout.stopNameFont = Xml.GetString(sn["font"], "Verdana");
                layout.stopNameSize = Xml.GetDouble(sn["size"], 7.0);
                layout.stopNameBold = Xml.GetDouble(sn["bold"], 0.0) != 0.0;
            }

            var rn = node["route_num"];
            if (rn != null)
            {
                // ★ ЗАЩИТА ОТ КОММЕНТАРИЕВ: Ищем только реальные теги <pos...>
                int posIndex = 0;
                foreach (XmlNode child in rn.ChildNodes)
                {
                    if (child.NodeType == XmlNodeType.Element && child.Name.StartsWith("pos"))
                    {
                        if (posIndex < layout.routeNum.Length)
                        {
                            layout.routeNum[posIndex] = ParsePoint(child);
                            posIndex++;
                        }
                    }
                }
                layout.routeNumFont = Xml.GetString(rn["font"], "Verdana");
                layout.routeNumSize = Xml.GetDouble(rn["size"], 12.0);
            }

            var sh = node["schedule_head"];
            if (sh != null)
            {
                layout.scheduleHead0 = ParsePoint(sh);
                layout.scheduleHeadFont = Xml.GetString(sh["font"], "Verdana");
                layout.scheduleHeadSize = Xml.GetDouble(sh["size"], 5.5);
            }

            var te = node["time_entry"];
            if (te != null)
            {
                layout.timeEntry = ParsePoint(te);
                layout.timeEntryFont = Xml.GetString(te["font"], "Verdana");
                layout.timeEntrySize = Xml.GetDouble(te["size"], 4.0);
            }

            if (node["hide_schedule"] != null) layout.show_schedule = Xml.GetDouble(node["hide_schedule"]) == 0.0;
            if (node["hide_intervals"] != null) layout.show_interval_mode = Xml.GetDouble(node["hide_intervals"]) == 0.0;

            return layout;
        }

        private static DoublePoint ParsePoint(XmlNode node)
		{
			if (node == null) return default(DoublePoint);
			return new DoublePoint(Xml.GetDouble(node["x"]), Xml.GetDouble(node["y"]));
		}

		private static ObjectModel.SphereModel LoadBSphere(XmlNode node)
		{
			double r = Xml.GetDouble(node["r"]);
			double x = Xml.GetDouble(node["x"]);
			double y = Xml.GetDouble(node["y"]);
			double z = Xml.GetDouble(node["z"]);
			return new ObjectModel.SphereModel(r, x, y, z);
		}

		public static void FindModel(byte index, string name, ref ObjectModel model, ref string dir)
		{
			try
			{
				model = null;
				foreach (ObjectModel item in objects[index])
				{
					if (item.name == name) { model = item; break; }
				}
				dir = model.dir;
			}
			catch { Logger.Log("ObjectLoader", "Object " + name + " not found!"); }
		}
	}
}
