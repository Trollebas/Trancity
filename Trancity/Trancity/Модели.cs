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

            string transportDir = Application.StartupPath + "\\Data\\Transport\\";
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
                    ParseModel(text, modelXmlPath);
                }
                catch (Exception ex)
                {
                    Logger.Log("ModelLoader", "Error in " + modelXmlPath + ": " + ex.GetType().Name + " — " + ex.Message);
                }
            }
        }

        private static void ParseModel(string directory, string modelXmlPath)
        {
            XmlDocument xmlDocument = new XmlDocument();
            xmlDocument.Load(modelXmlPath);

            XmlElement xmlElement = xmlDocument["Trancity"];
            if (xmlElement == null) return;

            XmlElement xmlElement2 = xmlElement["Doors"];
            if (xmlElement2 == null) return;

            МодельТранспорта модельТранспорта = new МодельТранспорта();

            for (int j = 0; j < xmlElement2.ChildNodes.Count; j++)
            {
                XmlNode xmlNode = xmlElement2.ChildNodes[j];
                if (xmlNode == null) continue;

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
            МодельТранспорта.Дополнение[] array = new МодельТранспорта.Дополнение[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = items.ChildNodes[i];
                int часть = (int)Xml.GetDouble(xmlNode["part"]);
                string innerText = SafeText(xmlNode["filename"]);
                int тип = (int)Xml.GetDouble(xmlNode["type"]);
                array[i] = new МодельТранспорта.Дополнение(часть, innerText, (Transport.Тип_дополнения)тип);
            }
            return array;
        }

        private static DoublePoint[][] LoadArrayOfDoublePoints(XmlNode items)
        {
            if (items == null) return new DoublePoint[0][];
            DoublePoint[][] array = new DoublePoint[items.ChildNodes.Count][];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = LoadDoublePoints(items.ChildNodes[i]);
            }
            return array;
        }

        private static Double3DPoint[][] LoadArrayOfDouble_3DPoints(XmlNode items)
        {
            if (items == null) return new Double3DPoint[0][];
            Double3DPoint[][] array = new Double3DPoint[items.ChildNodes.Count][];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = LoadDouble_3DPoints(items.ChildNodes[i]);
            }
            return array;
        }

        private static МодельТранспорта.Дверь[] LoadDoors(МодельТранспорта троллейбус, XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Дверь[0];
            МодельТранспорта.Дверь[] array = new МодельТранспорта.Дверь[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = items.ChildNodes[i];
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
                array[i] = new МодельТранспорта.Дверь(модель, часть, @double, double5, double2, double6, double3, double4, правые, дверьВодителя, номер);
            }
            return array;
        }

        private static Double3DPoint LoadDouble_3DPoint(XmlNode items)
        {
            return new Double3DPoint(Xml.GetDouble(items["x"]), Xml.GetDouble(items["y"]), Xml.GetDouble(items["z"]));
        }

        private static Double3DPoint[] LoadDouble_3DPoints(XmlNode items)
        {
            if (items == null) return new Double3DPoint[0];
            Double3DPoint[] array = new Double3DPoint[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = LoadDouble_3DPoint(items.ChildNodes[i]);
            }
            return array;
        }

        private static DoublePoint LoadDoublePoint(XmlNode items)
        {
            return new DoublePoint(Xml.GetDouble(items["x"]), Xml.GetDouble(items["y"]));
        }

        private static DoublePoint[] LoadDoublePoints(XmlNode items)
        {
            if (items == null) return new DoublePoint[0];
            DoublePoint[] array = new DoublePoint[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = LoadDoublePoint(items.ChildNodes[i]);
            }
            return array;
        }

        private static double[] LoadDoubles(XmlNode items)
        {
            if (items == null) return new double[0];
            double[] array = new double[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                array[i] = Xml.GetDouble(items.ChildNodes[i]);
            }
            return array;
        }

        private static МодельТранспорта.Штанга[] LoadShtangi(XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Штанга[0];
            МодельТранспорта.Штанга[] array = new МодельТранспорта.Штанга[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = items.ChildNodes[i];
                double @double = Xml.GetDouble(xmlNode["x"]);
                double double2 = Xml.GetDouble(xmlNode["y"]);
                double double3 = Xml.GetDouble(xmlNode["z"]);
                array[i] = new МодельТранспорта.Штанга(@double, double2, double3);
            }
            return array;
        }

        private static string[] LoadStrings(XmlNode items)
        {
            if (items != null)
            {
                string[] array = new string[items.ChildNodes.Count];
                for (int i = 0; i < array.Length; i++)
                {
                    array[i] = items.ChildNodes[i].InnerText;
                }
                return array;
            }
            return null;
        }

        private static МодельТранспорта.КолёснаяПара[] LoadWheels(string directory, XmlNode items)
        {
            if (items == null) return new МодельТранспорта.КолёснаяПара[0];
            МодельТранспорта.КолёснаяПара[] array = new МодельТранспорта.КолёснаяПара[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = items.ChildNodes[i];
                string dir = directory + SafeText(xmlNode["dir"]);
                string innerText = SafeText(xmlNode["filename"]);
                int часть = (int)Xml.GetDouble(xmlNode["part"]);
                double @double = Xml.GetDouble(xmlNode["x"]);
                double double2 = Xml.GetDouble(xmlNode["y"]);
                array[i] = new МодельТранспорта.КолёснаяПара(dir, innerText, часть, @double, double2);
            }
            return array;
        }

        private static МодельТранспорта.Хвост[] LoadTails(XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Хвост[0];
            МодельТранспорта.Хвост[] array = new МодельТранспорта.Хвост[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = items.ChildNodes[i];
                double ds = Xml.GetDouble(xmlNode["distance"]);
                string innerText = SafeText(xmlNode["filename"]);
                array[i] = new МодельТранспорта.Хвост(ds, innerText);
            }
            return array;
        }

        private static МодельТранспорта.Сочленение_new[] LoadNewMiddles(XmlNode items)
        {
            if (items == null) return new МодельТранспорта.Сочленение_new[0];
            МодельТранспорта.Сочленение_new[] array = new МодельТранспорта.Сочленение_new[items.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = items.ChildNodes[i];
                int ind = (int)Xml.GetDouble(xmlNode["index"]);
                int att = (int)Xml.GetDouble(xmlNode["target"]);
                double ds = Xml.GetDouble(xmlNode["distance"]);
                string innerText = SafeText(xmlNode["filename"]);
                array[i] = new МодельТранспорта.Сочленение_new(ds, innerText, ind, att);
            }
            return array;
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
            МодельТранспорта.Часть_пантографа[] array = new МодельТранспорта.Часть_пантографа[node.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = node.ChildNodes[i];
                double @double = Xml.GetDouble(xmlNode["height"]);
                string innerText = SafeText(xmlNode["filename"]);
                double double2 = Xml.GetDouble(xmlNode["width"]);
                double double3 = Xml.GetDouble(xmlNode["length"]);
                double double4 = Xml.GetDouble(xmlNode["norm_angel"]);
                array[i] = new МодельТранспорта.Часть_пантографа(innerText, @double, double2, double3, double4);
            }
            return array;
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
            МодельТранспорта.SphereModel[] array = new МодельТранспорта.SphereModel[node.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
                array[i] = LoadBSphere(node.ChildNodes[i]);
            return array;
        }

        private static МодельТранспорта.Тележка[] LoadBoogies(XmlNode node)
        {
            if (node == null) return new МодельТранспорта.Тележка[0];
            МодельТранспорта.Тележка[] array = new МодельТранспорта.Тележка[node.ChildNodes.Count];
            for (int i = 0; i < array.Length; i++)
            {
                XmlNode xmlNode = node.ChildNodes[i];
                int index = (int)Xml.GetDouble(xmlNode["index"]);
                string @string = Xml.GetString(xmlNode["filename"]);
                double @double = Xml.GetDouble(xmlNode["dist"]);
                array[i] = new МодельТранспорта.Тележка(index, @double, @string);
            }
            return array;
        }

        private static МодельТранспорта.Camera[] LoadCameras(XmlNode node)
        {
            if (node != null)
            {
                МодельТранспорта.Camera[] array = new МодельТранспорта.Camera[node.ChildNodes.Count];
                for (int i = 0; i < array.Length; i++)
                {
                    XmlNode xmlNode = node.ChildNodes[i];
                    double @double = Xml.GetDouble(xmlNode["x"]);
                    double double2 = Xml.GetDouble(xmlNode["y"]);
                    double double3 = Xml.GetDouble(xmlNode["z"]);
                    double double4 = Xml.GetDouble(xmlNode["rot_y"]);
                    double double5 = Xml.GetDouble(xmlNode["rot_z"]);
                    array[i] = new МодельТранспорта.Camera(@double, double2, double3, double4, double5);
                }
                return array;
            }
            return null;
        }
    }
}