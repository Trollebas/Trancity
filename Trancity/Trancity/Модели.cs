using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Xml;
using Engine;

namespace Trancity
{
    public static class Модели
    {
        public static readonly List<МодельТранспорта> Автобусы;
        public static readonly List<МодельТранспорта> Троллейбусы;
        public static readonly List<МодельТранспорта> Трамваи;

        static Модели()
        {
            Автобусы = new List<МодельТранспорта>();
            Троллейбусы = new List<МодельТранспорта>();
            Трамваи = new List<МодельТранспорта>();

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
            Автобусы.Clear();
            Троллейбусы.Clear();
            Трамваи.Clear();
            if (CityPackage.Root != null) ReadModels(CityPackage.Data("Transport"), true);
            if (!CityPackage.EditorOnly) ReadModels(Path.Combine(Application.StartupPath, @"Data\Transport"), false);
        }

        private static void ReadModels(string transportDir, bool packaged)
        {
            if (!Directory.Exists(transportDir))
            {
                Logger.Log("ModelLoader", "Directory not found: " + transportDir);
                return;
            }

            string[] directories;
            try
            {
                directories = Directory.GetDirectories(transportDir);
            }
            catch (Exception ex)
            {
                Logger.Log("ModelLoader", "GetDirectories failed: " + ex.Message);
                return;
            }

            for (int i = 0; i < directories.Length; i++)
            {
                string text = directories[i] + "\\";
                string modelXmlPath = text + "model.xml";

                if (!File.Exists(modelXmlPath))
                {
                    Logger.Log("ModelLoader", "model.xml not found in directory " + text);
                    continue;
                }

                // Каждый model.xml парсим в изолированном try/catch.
                // Раньше блок <Doors> был вне try — и NRE на отсутствующем
                // теге (dir/filename/type/...) убивал весь статический
                // конструктор, из-за чего падал даже WinForms-дизайнер.
                try
                {
                    ParseModel(text, modelXmlPath, packaged);
                }
                catch (Exception ex)
                {
                    Logger.Log("ModelLoader", "Error in " + modelXmlPath + ": " + ex.GetType().Name + " — " + ex.Message);
                }
            }
        }

        private static void ParseModel(string directory, string modelXmlPath, bool packaged)
        {
            XmlDocument xmlDocument = new XmlDocument { XmlResolver = null };
            xmlDocument.Load(modelXmlPath);

            XmlElement xmlElement = xmlDocument["Trancity"];
            if (xmlElement == null) return;

            XmlElement xmlElement2 = xmlElement["Doors"];
            if (xmlElement2 == null) return;

            МодельТранспорта модельТранспорта = new МодельТранспорта();
            модельТранспорта.FromPackage = packaged;

            foreach (XmlNode xmlNode in xmlElement2.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;

                // Модель двери может быть опциональной частью — пропускаем
                // неполные описания, но не валим загрузку всей модели.
                string dirText = SafeText(xmlNode["dir"]);
                string filenameText = SafeText(xmlNode["filename"]);
                if (dirText == null || filenameText == null)
                {
                    Logger.Log("ModelLoader", "Door in " + modelXmlPath + " has no dir/filename; skipped");
                    continue;
                }

                МодельДверей.Тип тип = (МодельДверей.Тип)Xml.GetDouble(xmlNode["type"]);
                string dir = directory + dirText;
                double @double = Xml.GetDouble(xmlNode["length"]);
                double double2 = Xml.GetDouble(xmlNode["height"]);
                double double3 = Xml.GetDouble(xmlNode["width"]);

                if (модельТранспорта.модельДверей != null)
                {
                    модельТранспорта.модельДверей.Add(new МодельДверей(тип, dir, filenameText, @double, double2, double3));
                }
            }

            XmlElement xmlElement3 = xmlElement["Model"];
            if (xmlElement3 == null) return;

            XmlNode firstChild = xmlElement3.FirstChild;
            while (firstChild != null && firstChild.NodeType != XmlNodeType.Element)
                firstChild = firstChild.NextSibling;
            if (firstChild == null) return;

            switch (firstChild.Name.ToLower())
            {
                case "trolleybus":
                    LoadTrolleybus(модельТранспорта, directory, firstChild);
                    Троллейбусы.Add(модельТранспорта);
                    break;
                case "bus":
                    LoadTrolleybus(модельТранспорта, directory, firstChild);
                    Автобусы.Add(модельТранспорта);
                    break;
                case "tramway":
                    LoadTramway(модельТранспорта, directory, firstChild);
                    Трамваи.Add(модельТранспорта);
                    break;
            }
        }

        /// <summary>
        /// Безопасно достаёт InnerText из XmlNode. Раньше в коде было
        /// xmlNode["dir"].InnerText — если тега нет, получаем NRE.
        /// </summary>
        private static string SafeText(XmlNode node)
        {
            return node?.InnerText;
        }

        private static string RequireText(XmlNode node, string what, string path)
        {
            var t = node?.InnerText;
            if (string.IsNullOrEmpty(t))
            {
                Logger.Log("ModelLoader", "Missing <" + what + "> in " + path);
            }
            return t;
        }

        private static void LoadTrolleybus(МодельТранспорта транспорт, string directory1, XmlNode element3)
        {
            транспорт.name = SafeText(element3["name"]);
            транспорт.dir = directory1 + SafeText(element3["dir"]);
            транспорт.filename = SafeText(element3["filename"]);

            транспорт.хвостFilename = LoadStrings(element3["tail_filename"]);
            транспорт.хвостDist1 = LoadDoubles(element3["tail_dist_1"]);
            транспорт.хвостDist2 = LoadDoubles(element3["tail_dist_2"]);
            транспорт.сочленениеFilename = LoadStrings(element3["middle_filename"]);

            транспорт.дополнения = LoadAdditions(element3["additions"]);
            транспорт.количествоДверей = (int)Xml.GetDouble(element3["door_count"]);
            транспорт.двери = LoadDoors(транспорт, element3["doors"]);
            транспорт.радиусКолёс = Xml.GetDouble(element3["wheel_radius"]);
            транспорт.колёсныеПары = LoadWheels(directory1, element3["wheels"]);

            транспорт.штангиDir = directory1 + SafeText(element3["shtangi_dir"]);
            транспорт.штангиFilename = SafeText(element3["shtangi_filename"]);
            транспорт.штангиПолнаяДлина = Xml.GetDouble(element3["shtangi_full_length"]);
            транспорт.штангиУголMin = Xml.GetDouble(element3["shtangi_angle_min"]);
            транспорт.штанги = LoadShtangi(element3["shtangi"]);
            транспорт.руль = LoadSteering(directory1, element3["steering"]);
            транспорт.ах = LoadStandaloneMotion(element3["standalone_motion"]);
            транспорт.табличка = Load_VPark_Tabl(element3["tabl_v_park"]);
            транспорт.нарядPos = LoadDouble_3DPoint(element3["narad_pos"]);
            транспорт.cameras = LoadCameras(element3["cameras"]);

            try
            {
                транспорт.bsphere = LoadBSphere(element3["bounding_sphere"]);
                транспорт.tails_bsphere = LoadBSpheres(element3["tails_bounding_sphere"]);
            }
            catch
            {
                транспорт.hasnt_bbox = true;
                Logger.Log("ModelLoader", "Bounding spheres not loaded for " + транспорт.name);
            }

            транспорт.занятыеПоложения = LoadDoublePoints(element3["occupied_locations"]);
            транспорт.занятыеПоложенияХвостов = LoadArrayOfDoublePoints(element3["tails_occupied_locations"]);
            // У части сочленённых моделей контур заканчивается у передней оси,
            // хотя за ней ещё расположена передняя дверь и бампер.
            if (транспорт.занятыеПоложенияХвостов.Length > 0 && транспорт.занятыеПоложения.Length > 0)
            {
                double front = 0, halfWidth = 0, doorFront = 0;
                foreach (var point in транспорт.занятыеПоложения)
                {
                    front = Math.Max(front, point.x);
                    halfWidth = Math.Max(halfWidth, Math.Abs(point.y));
                }
                foreach (var door in транспорт.двери)
                    if (door.часть == 0) doorFront = Math.Max(doorFront, Math.Max(door.p1.x, door.p2.x));
                if (doorFront > front)
                {
                    double bumper = doorFront + 0.5;
                    var contour = new List<DoublePoint>(транспорт.занятыеПоложения);
                    contour.Add(new DoublePoint(bumper, halfWidth));
                    contour.Add(new DoublePoint(bumper, -halfWidth));
                    транспорт.занятыеПоложения = contour.ToArray();
                }
            }
            транспорт.системаУправления = SafeText(element3["control_system"]);
        }

        private static void LoadTramway(МодельТранспорта трамвай, string directory1, XmlNode element3)
        {
            трамвай.name = SafeText(element3["name"]);
            трамвай.dir = directory1 + SafeText(element3["dir"]);
            трамвай.filename = SafeText(element3["filename"]);

            трамвай.tails = LoadTails(element3["tails"]);
            try
            {
                трамвай.сочленения = LoadNewMiddles(element3["middles"]);
            }
            catch
            {
            }
            трамвай.дополнения = LoadAdditions(element3["additions"]);
            трамвай.количествоДверей = (int)Xml.GetDouble(element3["door_count"]);
            трамвай.двери = LoadDoors(трамвай, element3["doors"]);

            трамвай.axisfilename = SafeText(element3["axis_filename"]);
            трамвай.telegafilename = SafeText(element3["telegi_filename"]);
            трамвай.расстояние_между_осями = Xml.GetDouble(element3["axis_dist"]);
            трамвай.axis_radius = Xml.GetDouble(element3["axis_radius"]);
            трамвай.тележки = LoadBoogies(element3["telegi"]);
            трамвай.пантограф = LoadPantograph(directory1, element3["pantograph"]);
            трамвай.табличка = Load_VPark_Tabl(element3["tabl_v_park"]);
            трамвай.нарядPos = LoadDouble_3DPoint(element3["narad_pos"]);
            трамвай.cameras = LoadCameras(element3["cameras"]);

            try
            {
                трамвай.bsphere = LoadBSphere(element3["bounding_sphere"]);
                трамвай.tails_bsphere = LoadBSpheres(element3["tails_bounding_sphere"]);
            }
            catch
            {
                трамвай.hasnt_bbox = true;
                Logger.Log("ModelLoader", "Bounding spheres not loaded for " + трамвай.name);
            }

            трамвай.занятыеПоложения = LoadDoublePoints(element3["occupied_locations"]);
            трамвай.занятыеПоложенияХвостов = LoadArrayOfDoublePoints(element3["tails_occupied_locations"]);
            трамвай.системаУправления = SafeText(element3["control_system"]);
        }

        private static МодельТранспорта.Руль LoadSteering(string directory, XmlNode node)
        {
            if (node != null)
            {
                string d = directory + SafeText(node["dir"]);
                string innerText = SafeText(node["filename"]);
                double @double = Xml.GetDouble(node["x"]);
                double double2 = Xml.GetDouble(node["y"]);
                double double3 = Xml.GetDouble(node["z"]);
                double double4 = Xml.GetDouble(node["angle"]);
                return new МодельТранспорта.Руль(d, innerText, @double, double2, double3, double4);
            }
            return null;
        }

        private static МодельТранспорта.АХ LoadStandaloneMotion(XmlNode node)
        {
            if (node != null)
            {
                double @double = Xml.GetDouble(node["battery_power"]);
                double double2 = Xml.GetDouble(node["acceleration"]);
                return new МодельТранспорта.АХ(@double, double2);
            }
            return null;
        }

        private static МодельТранспорта.Дополнение[] LoadAdditions(XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Дополнение[0];
            var list = new List<МодельТранспорта.Дополнение>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                int часть = (int)Xml.GetDouble(xmlNode["part"]);
                string innerText = SafeText(xmlNode["filename"]);
                int тип = (int)Xml.GetDouble(xmlNode["type"]);
                list.Add(new МодельТранспорта.Дополнение(часть, innerText, (Transport.Тип_дополнения)тип));
            }
            return list.ToArray();
        }

        private static DoublePoint[][] LoadArrayOfDoublePoints(XmlNode items)
        {
            if (items == null) return new DoublePoint[0][];
            var list = new List<DoublePoint[]>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                list.Add(LoadDoublePoints(xmlNode));
            }
            return list.ToArray();
        }

        private static Double3DPoint[][] LoadArrayOfDouble_3DPoints(XmlNode items)
        {
            if (items == null) return new Double3DPoint[0][];
            var list = new List<Double3DPoint[]>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                list.Add(LoadDouble_3DPoints(xmlNode));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Дверь[] LoadDoors(МодельТранспорта троллейбус, XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Дверь[0];
            var list = new List<МодельТранспорта.Дверь>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                int index = (int)Xml.GetDouble(xmlNode["model"]);
                МодельДверей модель = троллейбус.модельДверей[index];
                int часть = (int)Xml.GetDouble(xmlNode["part"]);
                double @double = Xml.GetDouble(xmlNode["x0"]);
                double double2 = Xml.GetDouble(xmlNode["x1"]);
                double double3 = Xml.GetDouble(xmlNode["y0"]);
                double double4 = Xml.GetDouble(xmlNode["y1"]);
                double double5 = Xml.GetDouble(xmlNode["z0"]);
                double double6 = Xml.GetDouble(xmlNode["z1"]);
                bool правые = Xml.GetDouble(xmlNode["right"]) != 0.0;
                bool дверьВодителя = Xml.GetDouble(xmlNode["driver"]) != 0.0;
                int номер = (int)Xml.GetDouble(xmlNode["index"]);
                list.Add(new МодельТранспорта.Дверь(модель, часть, @double, double5, double2, double6, double3, double4, правые, дверьВодителя, номер));
            }
            return list.ToArray();
        }

        private static Double3DPoint LoadDouble_3DPoint(XmlNode items)
        {
            return new Double3DPoint(Xml.GetDouble(items["x"]), Xml.GetDouble(items["y"]), Xml.GetDouble(items["z"]));
        }

        private static Double3DPoint[] LoadDouble_3DPoints(XmlNode items)
        {
            if (items == null) return new Double3DPoint[0];
            var list = new List<Double3DPoint>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                list.Add(LoadDouble_3DPoint(xmlNode));
            }
            return list.ToArray();
        }

        private static DoublePoint LoadDoublePoint(XmlNode items)
        {
            return new DoublePoint(Xml.GetDouble(items["x"]), Xml.GetDouble(items["y"]));
        }

        private static DoublePoint[] LoadDoublePoints(XmlNode items)
        {
            if (items == null) return new DoublePoint[0];
            var list = new List<DoublePoint>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                list.Add(LoadDoublePoint(xmlNode));
            }
            return list.ToArray();
        }

        private static double[] LoadDoubles(XmlNode items)
        {
            if (items == null) return new double[0];
            var list = new List<double>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                list.Add(Xml.GetDouble(xmlNode));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Штанга[] LoadShtangi(XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Штанга[0];
            var list = new List<МодельТранспорта.Штанга>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                double @double = Xml.GetDouble(xmlNode["x"]);
                double double2 = Xml.GetDouble(xmlNode["y"]);
                double double3 = Xml.GetDouble(xmlNode["z"]);
                list.Add(new МодельТранспорта.Штанга(@double, double2, double3));
            }
            return list.ToArray();
        }

        private static string[] LoadStrings(XmlNode items)
        {
            if (items != null)
            {
                var list = new List<string>();
                foreach (XmlNode xmlNode in items.ChildNodes)
                {
                    if (xmlNode.NodeType != XmlNodeType.Element) continue;
                    list.Add(xmlNode.InnerText);
                }
                return list.ToArray();
            }
            return null;
        }

        private static МодельТранспорта.КолёснаяПара[] LoadWheels(string directory, XmlNode items)
        {
            if (items == null) return new МодельТранспорта.КолёснаяПара[0];
            var list = new List<МодельТранспорта.КолёснаяПара>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                string dir = directory + SafeText(xmlNode["dir"]);
                string innerText = SafeText(xmlNode["filename"]);
                int часть = (int)Xml.GetDouble(xmlNode["part"]);
                double @double = Xml.GetDouble(xmlNode["x"]);
                double double2 = Xml.GetDouble(xmlNode["y"]);
                list.Add(new МодельТранспорта.КолёснаяПара(dir, innerText, часть, @double, double2));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Хвост[] LoadTails(XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Хвост[0];
            var list = new List<МодельТранспорта.Хвост>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                double ds = Xml.GetDouble(xmlNode["distance"]);
                string innerText = SafeText(xmlNode["filename"]);
                list.Add(new МодельТранспорта.Хвост(ds, innerText));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Сочленение_new[] LoadNewMiddles(XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Сочленение_new[0];
            var list = new List<МодельТранспорта.Сочленение_new>();
            foreach (XmlNode xmlNode in items.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                int ind = (int)Xml.GetDouble(xmlNode["index"]);
                int att = (int)Xml.GetDouble(xmlNode["target"]);
                double ds = Xml.GetDouble(xmlNode["distance"]);
                string innerText = SafeText(xmlNode["filename"]);
                list.Add(new МодельТранспорта.Сочленение_new(ds, innerText, ind, att));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Пантограф LoadPantograph(string directory, XmlNode node)
        {
            if (node == null)
                throw new System.IO.InvalidDataException("Missing <pantograph> in model.xml");
            string d = directory + SafeText(node["dir"]);
            double @double = Xml.GetDouble(node["x"]);
            double double2 = Xml.GetDouble(node["y"]);
            double double3 = Xml.GetDouble(node["z"]);
            double double4 = Xml.GetDouble(node["min_height"]);
            double double5 = Xml.GetDouble(node["max_height"]);
            double dist = Math.Abs(Xml.GetDouble(node["dist"]));
            return new МодельТранспорта.Пантограф(d, @double, double2, double3, double4, double5, dist,
                                                  LoadPantographsParts(node["parts"]));
        }

        private static МодельТранспорта.Часть_пантографа[] LoadPantographsParts(XmlNode node)
        {
            if (node == null) return new МодельТранспорта.Часть_пантографа[0];
            var list = new List<МодельТранспорта.Часть_пантографа>();
            foreach (XmlNode xmlNode in node.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                double @double = Xml.GetDouble(xmlNode["height"]);
                string innerText = SafeText(xmlNode["filename"]);
                double double2 = Xml.GetDouble(xmlNode["width"]);
                double double3 = Xml.GetDouble(xmlNode["length"]);
                double double4 = Xml.GetDouble(xmlNode["norm_angel"]);
                list.Add(new МодельТранспорта.Часть_пантографа(innerText, @double, double2, double3, double4));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Табличка Load_VPark_Tabl(XmlNode node)
        {
            if (node != null)
            {
                string innerText = SafeText(node["filename"]);
                double @double = Xml.GetDouble(node["x"]);
                double double2 = Xml.GetDouble(node["y"]);
                double double3 = Xml.GetDouble(node["z"]);
                return new МодельТранспорта.Табличка(innerText, @double, double2, double3);
            }
            return null;
        }

        private static МодельТранспорта.SphereModel LoadBSphere(XmlNode node)
        {
            if (node == null) throw new System.ArgumentNullException("node", "bounding_sphere missing");
            double @double = Xml.GetDouble(node["r"]);
            double double2 = Xml.GetDouble(node["x"]);
            double double3 = Xml.GetDouble(node["y"]);
            double double4 = Xml.GetDouble(node["z"]);
            return new МодельТранспорта.SphereModel(@double, double2, double3, double4);
        }

        private static МодельТранспорта.SphereModel[] LoadBSpheres(XmlNode node)
        {
            if (node == null) throw new System.ArgumentNullException("node", "tails_bounding_sphere missing");
            var list = new List<МодельТранспорта.SphereModel>();
            foreach (XmlNode xmlNode in node.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                list.Add(LoadBSphere(xmlNode));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Тележка[] LoadBoogies(XmlNode node)
        {
            if (node == null) return new МодельТранспорта.Тележка[0];
            var list = new List<МодельТранспорта.Тележка>();
            foreach (XmlNode xmlNode in node.ChildNodes)
            {
                if (xmlNode.NodeType != XmlNodeType.Element) continue;
                int index = (int)Xml.GetDouble(xmlNode["index"]);
                string @string = Xml.GetString(xmlNode["filename"]);
                double @double = Xml.GetDouble(xmlNode["dist"]);
                list.Add(new МодельТранспорта.Тележка(index, @double, @string));
            }
            return list.ToArray();
        }

        private static МодельТранспорта.Camera[] LoadCameras(XmlNode node)
        {
            if (node != null)
            {
                var list = new List<МодельТранспорта.Camera>();
                foreach (XmlNode xmlNode in node.ChildNodes)
                {
                    if (xmlNode.NodeType != XmlNodeType.Element) continue;
                    double @double = Xml.GetDouble(xmlNode["x"]);
                    double double2 = Xml.GetDouble(xmlNode["y"]);
                    double double3 = Xml.GetDouble(xmlNode["z"]);
                    double double4 = Xml.GetDouble(xmlNode["rot_y"]);
                    double double5 = Xml.GetDouble(xmlNode["rot_z"]);
                    list.Add(new МодельТранспорта.Camera(@double, double2, double3, double4, double5));
                }
                return list.ToArray();
            }
            return null;
        }
    }
}
