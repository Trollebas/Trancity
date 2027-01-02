using Common;
using Engine;
using SlimDX;
using SlimDX.Direct3D9;
using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Trancity
{
    public class SkyBox : MeshObject, MeshObject.ICustomCreation, IMatrixObject
    {
        private MeshVertex[] vertexes;
        private Effect effect;
        internal Effect DeviceEffect => effect;
        private bool created;

        public static bool draw;

        /// <summary>
        /// ★ Путь к выбранному .fx без расширения, относительно Data\Skybox\.
        ///   Примеры:
        ///     "shader_test"        → Data\Skybox\shader_test.fx
        ///     "Закат\sunset"       → Data\Skybox\Закат\sunset.fx
        ///     "Закат" (старый)     → первый .fx в папке
        ///   null / ""  → использовать дефолт (первый найденный).
        /// </summary>
        public static string SelectedFx = null;

        public virtual int MatricesCount => 1;

        private static readonly string[] _textureExts =
            new string[] { ".jpg", ".jpeg", ".png", ".bmp", ".dds" };

        private static string SkyboxRoot
        {
            get { return CityPackage.Data("Skybox"); }
        }

        /// <summary>
        /// Найденный скайбокс: shader + texture.
        /// </summary>
        public class SkyboxInfo
        {
            public string Label;    // для списка в Options
            public string Value;    // для options.ini
            public string FxPath;   // полный путь к .fx
            public string TexPath;  // полный путь к текстуре
        }

        /// <summary>
        /// Ищет текстуру с тем же базовым именем, что и .fx.
        /// </summary>
        private static string FindPartnerTexture(string dir, string baseName)
        {
            for (int i = 0; i < _textureExts.Length; i++)
            {
                string p = dir + "\\" + baseName + _textureExts[i];
                if (System.IO.File.Exists(p)) return p;
            }
            return null;
        }

        /// <summary>
        /// Ищет первую попавшуюся текстуру в папке (кроме шейдеров).
        /// </summary>
        private static string FindAnyTexture(string dir)
        {
            if (string.IsNullOrEmpty(dir)) return null;
            try
            {
                if (!System.IO.Directory.Exists(dir)) return null;
                for (int e = 0; e < _textureExts.Length; e++)
                {
                    string[] files = System.IO.Directory.GetFiles(dir, "*" + _textureExts[e]);
                    for (int i = 0; i < files.Length; i++)
                    {
                        string nm = System.IO.Path.GetFileNameWithoutExtension(files[i]);
                        if (nm == "shader_test") continue;
                        return files[i];
                    }
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Сканирует папку dir на .fx и текстуры. folder — имя подпапки
        /// (пусто для корня). Результаты добавляются в list.
        /// </summary>
        private static void ScanDir(string dir, string folder, List<SkyboxInfo> list)
        {
            string[] fxFiles;
            try
            {
                if (!System.IO.Directory.Exists(dir)) return;
                fxFiles = System.IO.Directory.GetFiles(dir, "*.fx");
            }
            catch { return; }

            for (int i = 0; i < fxFiles.Length; i++)
            {
                string fxName = System.IO.Path.GetFileNameWithoutExtension(fxFiles[i]);

                string texPath = FindPartnerTexture(dir, fxName);
                if (texPath == null) texPath = FindAnyTexture(dir);
                if (texPath == null) continue;

                string value = string.IsNullOrEmpty(folder)
                    ? fxName
                    : folder + "\\" + fxName;

                // Метка: <folder>/<fx> для подпапок, <fx> для корня.
                // Для «shader_test» в корне показываем «Стандартный».
                string label;
                if (string.IsNullOrEmpty(folder))
                    label = (fxName == "shader_test") ? "Стандартный" : fxName;
                else
                    label = folder + " / " + fxName;

                var info = new SkyboxInfo();
                info.Label = label;
                info.Value = value;
                info.FxPath = fxFiles[i];
                info.TexPath = texPath;
                list.Add(info);
            }
        }

        /// <summary>
        /// Полное сканирование Data\Skybox\: корень + все подпапки.
        /// </summary>
        public static SkyboxInfo[] EnumerateSkyboxes()
        {
            var list = new List<SkyboxInfo>();

            string root = SkyboxRoot;
            if (!System.IO.Directory.Exists(root)) return list.ToArray();

            // Корень
            ScanDir(root, "", list);

            // Подпапки
            string[] dirs;
            try { dirs = System.IO.Directory.GetDirectories(root); }
            catch { dirs = new string[0]; }

            for (int i = 0; i < dirs.Length; i++)
            {
                string name = System.IO.Path.GetFileName(dirs[i]);
                if (string.IsNullOrEmpty(name)) continue;
                ScanDir(dirs[i], name, list);
            }

            return list.ToArray();
        }

        public override void CreateMesh()
        {
            string root = SkyboxRoot;
            string fxPath = null;
            string texPath = null;

            // ─── 1) Явно выбранный .fx ───
            if (!string.IsNullOrEmpty(SelectedFx))
            {
                string candidateFx = root + "\\" + SelectedFx + ".fx";

                // Старый формат: SelectedFx — имя ПАПКИ, а не путь к .fx.
                // Если с расширением .fx файла нет, но есть папка — берём
                // первый .fx из неё.
                if (!System.IO.File.Exists(candidateFx)
                    && System.IO.Directory.Exists(root + "\\" + SelectedFx))
                {
                    var infos = EnumerateSkyboxes();
                    string folderPath = root + "\\" + SelectedFx;
                    for (int i = 0; i < infos.Length; i++)
                    {
                        if (System.IO.Path.GetDirectoryName(infos[i].FxPath) == folderPath)
                        {
                            candidateFx = infos[i].FxPath;
                            texPath = infos[i].TexPath;
                            break;
                        }
                    }
                }

                if (System.IO.File.Exists(candidateFx))
                {
                    fxPath = candidateFx;
                    if (texPath == null)
                    {
                        string dir = System.IO.Path.GetDirectoryName(candidateFx);
                        string baseName = System.IO.Path.GetFileNameWithoutExtension(candidateFx);
                        texPath = FindPartnerTexture(dir, baseName);
                        if (texPath == null) texPath = FindAnyTexture(dir);
                    }
                }
            }

            // ─── 2) Fallback: первый найденный (обычно shader_test в корне) ───
            if (fxPath == null || texPath == null)
            {
                var all = EnumerateSkyboxes();
                if (all.Length > 0)
                {
                    fxPath = all[0].FxPath;
                    texPath = all[0].TexPath;
                }

                if (!string.IsNullOrEmpty(SelectedFx))
                {
                    Logger.Log("SkyBox",
                        "skybox '" + SelectedFx + "' not found, using fallback");
                }
            }

            if (fxPath == null || texPath == null)
            {
                Logger.Log("SkyBox", "no skybox found — disabled");
                created = false;
                return;
            }

            meshDir = System.IO.Path.GetDirectoryName(fxPath) + "\\";

            try
            {
                effect = Effect.FromFile(MyDirect3D.device, fxPath, ShaderFlags.SkipValidation);
                effect.Technique = "simple_skybox";
            }
            catch (Exception ex)
            {
                Logger.Log("SkyBox", "shader load fail: " + ex.Message);
                created = false;
                return;
            }

            Logger.Log("SkyBox", "loaded fx='" + fxPath + "'  tex='" + texPath + "'");

            _meshMaterials = new Material[1];
            _meshMaterials[0] = default(Material);
            _meshMaterials[0].Diffuse = new Color4(1f, 1f, 1f, 1f);
            _meshMaterials[0].Specular = new Color4(1f, 1f, 1f, 1f);
            _meshMaterials[0].Ambient = new Color4(1f, 0f, 0f, 0f);
            _meshMaterials[0].Emissive = new Color4(1f, 0f, 0f, 0f);
            _meshMaterials[0].Power = 0f;

            _meshTextures = new Texture[1];
            LoadTexture(0, texPath);

            CreateCustomMesh();
            created = true;
        }

        public void CreateCustomMesh()
        {
            vertexes = new MeshVertex[36];
            vertexes[0].Position = new Vector3(1f, -1f, 1f);
            vertexes[0].texcoord = new Vector2(0.5f, 0.66566f);
            vertexes[1].Position = new Vector3(1f, 1f, 1f);
            vertexes[1].texcoord = new Vector2(0.5f, 0.33433f);
            vertexes[2].Position = new Vector3(1f, -1f, -1f);
            vertexes[2].texcoord = new Vector2(0.75f, 0.66566f);
            vertexes[3] = vertexes[2];
            vertexes[4] = vertexes[1];
            vertexes[5].Position = new Vector3(1f, 1f, -1f);
            vertexes[5].texcoord = new Vector2(0.75f, 0.33433f);
            vertexes[6] = vertexes[2];
            vertexes[7] = vertexes[5];
            vertexes[8].Position = new Vector3(-1f, -1f, -1f);
            vertexes[8].texcoord = new Vector2(1f, 0.66566f);
            vertexes[9] = vertexes[5];
            vertexes[10].Position = new Vector3(-1f, 1f, -1f);
            vertexes[10].texcoord = new Vector2(1f, 0.33433f);
            vertexes[11] = vertexes[8];
            vertexes[12].Position = new Vector3(-1f, -1f, -1f);
            vertexes[12].texcoord = new Vector2(0f, 0.66566f);
            vertexes[13].Position = new Vector3(-1f, 1f, -1f);
            vertexes[13].texcoord = new Vector2(0f, 0.33433f);
            vertexes[14].Position = new Vector3(-1f, -1f, 1f);
            vertexes[14].texcoord = new Vector2(0.25f, 0.66666f);
            vertexes[16] = vertexes[13];
            vertexes[15] = vertexes[14];
            vertexes[17].Position = new Vector3(-1f, 1f, 1f);
            vertexes[17].texcoord = new Vector2(0.25f, 0.33433f);
            vertexes[18] = vertexes[14];
            vertexes[19] = vertexes[17];
            vertexes[20] = vertexes[0];
            vertexes[21] = vertexes[17];
            vertexes[22] = vertexes[1];
            vertexes[23] = vertexes[0];
            vertexes[24].Position = new Vector3(-1f, -1f, 1f);
            vertexes[24].texcoord = new Vector2(0.25021f, 0.66666f);
            vertexes[25].Position = new Vector3(1f, -1f, 1f);
            vertexes[25].texcoord = new Vector2(0.499f, 0.66566f);
            vertexes[26].Position = new Vector3(1f, -1f, -1f);
            vertexes[26].texcoord = new Vector2(0.499f, 0.999f);
            vertexes[28] = vertexes[26];
            vertexes[27] = vertexes[24];
            vertexes[29].Position = new Vector3(-1f, -1f, -1f);
            vertexes[29].texcoord = new Vector2(0.2502f, 0.999f);
            vertexes[30].Position = new Vector3(1f, 1f, 1f);
            vertexes[30].texcoord = new Vector2(0.4989f, 0.33433f);
            vertexes[31].Position = new Vector3(-1f, 1f, 1f);
            vertexes[31].texcoord = new Vector2(0.2502f, 0.33433f);
            vertexes[32].Position = new Vector3(1f, 1f, -1f);
            vertexes[32].texcoord = new Vector2(0.4989f, 0.0004f);
            vertexes[33] = vertexes[31];
            vertexes[34].Position = new Vector3(-1f, 1f, -1f);
            vertexes[34].texcoord = new Vector2(0.2502f, 0.0004f);
            vertexes[35] = vertexes[32];
        }

        public virtual Matrix GetMatrix(int index)
        {
            return Matrix.Translation(
                (float)MyDirect3D.Camera_Position.x,
                (float)MyDirect3D.Camera_Position.y,
                (float)MyDirect3D.Camera_Position.z);
        }

        public virtual void CustomRender()
        {
            if (_meshMaterials == null || _meshMaterials.Length == 0) return;
            if (_meshTextures == null || _meshTextures.Length == 0
                || _meshTextures[0] == null) return;
            if (MyDirect3D.Alpha || !created) return;

            using (var declaration = new VertexDeclaration(MyDirect3D.device, MeshVertex.Format))
            {
                MyDirect3D.device.VertexDeclaration = declaration;
                effect.SetTexture("texture0", _meshTextures[0]);
                effect.SetValue("hasTexture", value: true);
                effect.SetValue("intencity", MyDirect3D.light_intency);
                effect.SetValue("worldViewProjection",
                    ((IMatrixObject)this).GetMatrix(0)
                    * MyDirect3D.device.GetTransform(TransformState.Projection));
                effect.Begin(FX.None);
                try
                {
                    effect.BeginPass(0);
                    try
                    {
                        MyDirect3D.device.DrawUserPrimitives(
                            PrimitiveType.TriangleList, vertexes.Length / 3, vertexes);
                    }
                    finally { effect.EndPass(); }
                }
                finally { effect.End(); }
            }
        }
    }
}