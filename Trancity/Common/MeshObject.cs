using Engine;
using SlimDX;
using SlimDX.Direct3D9;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Trancity;

namespace Common
{
	public class MeshObject
	{
		public interface ICustomCreation : IMatrixObject
		{
			void CreateCustomMesh();

			void CustomRender();
		}

		public interface IFromFile : IMatrixObject
		{
			string Filename { get; }
		}

		private struct MeshFileStruct
		{
			public string filename;

			public Mesh mesh;

			public Material[] materials;

			public Texture[] textures;

			public string[] textureFilenames;
		}

        private struct RenderStruct : IComparable<RenderStruct>
        {
            public Material material;
            public Texture texture;
            public Mesh mesh;
            public int subset;
            public Matrix matrix;
            public bool isPreview;
            public bool highlightedRoad;

            public RenderStruct(Material material, Texture texture, Mesh mesh,
                int subset, Matrix matrix, bool isPreview = false, bool highlightedRoad = false)
            {
                this.material = material;
                this.texture = texture;
                this.mesh = mesh;
                this.subset = subset;
                this.matrix = matrix;
                this.isPreview = isPreview;
                this.highlightedRoad = highlightedRoad;
            }

            public int CompareTo(RenderStruct b)
            {
                RenderStruct a = this;

                // ★ Превью — всегда в конец очереди. Так SetRenderState(ZEnable)
                //   переключается максимум дважды за кадр.
                if (a.isPreview != b.isPreview)
                    return a.isPreview.CompareTo(b.isPreview);
                // При равной глубине выделенный путь виден, но объекты выше него сохраняются.
                if (a.highlightedRoad != b.highlightedRoad)
                    return a.highlightedRoad.CompareTo(b.highlightedRoad);

                // 1) Текстура — главный ключ.
                if (!ReferenceEquals(a.texture, b.texture))
                    return System.Runtime.CompilerServices.RuntimeHelpers
                           .GetHashCode(a.texture)
                           .CompareTo(System.Runtime.CompilerServices.RuntimeHelpers
                                      .GetHashCode(b.texture));

                // 2) Материал.
                int ambient = a.material.Ambient.ToArgb().CompareTo(b.material.Ambient.ToArgb());
                if (ambient != 0) return ambient;

                // 3) Меш — последний ключ.
                return System.Runtime.CompilerServices.RuntimeHelpers
                       .GetHashCode(a.mesh)
                       .CompareTo(System.Runtime.CompilerServices.RuntimeHelpers
                                  .GetHashCode(b.mesh));
            }
        }

        protected struct TextureFileStruct
		{
			public string filename;

			public Texture texture;
		}

		protected struct MeshVertex
		{
			public Vector3 Position;

			public Vector3 Normal;

			public Vector2 texcoord;

			public static VertexElement[] Format => new VertexElement[4]
			{
				new VertexElement(0, 0, DeclarationType.Float3, DeclarationMethod.Default, DeclarationUsage.Position, 0),
				new VertexElement(0, 12, DeclarationType.Float3, DeclarationMethod.Default, DeclarationUsage.Normal, 0),
				new VertexElement(0, 24, DeclarationType.Float2, DeclarationMethod.Default, DeclarationUsage.TextureCoordinate, 0),
				VertexElement.VertexDeclarationEnd
			};

			public MeshVertex(Vector3 pos, Vector3 norm, Vector2 uv)
			{
				Position = pos;
				Normal = norm;
				texcoord = uv;
			}
		}

		public string[] extraMeshDirs = new string[0];

		private Mesh _mesh;

        public Material? CustomMaterial = null;
        internal bool EditorSelected;
        internal bool HasEditorMesh => _mesh != null;

        internal bool HitFromAbove(DoublePoint cursor, Matrix transform, double top)
        {
            if (_mesh == null || _mesh.Disposed) return false;
            var origin = new Vector3((float)cursor.x, (float)top, (float)cursor.y);
            var local = Vector3.TransformCoordinate(origin, Matrix.Invert(transform));
            return _mesh.Intersects(new Ray(local, -Vector3.UnitY));
        }

        protected static void SwapField<T>(ref T a, ref T b)
        {
            T tmp = a;
            a = b;
            b = tmp;
        }

        // Геометрия и материалы меняются вместе, привязки и положение остаются у экземпляра.
        protected void SwapGeometry(MeshObject other)
        {
            SwapField(ref filename, ref other.filename);
            SwapField(ref meshDir, ref other.meshDir);
            SwapField(ref _mesh, ref other._mesh);
            SwapField(ref _meshMaterials, ref other._meshMaterials);
            SwapField(ref _meshTextures, ref other._meshTextures);
            SwapField(ref _meshTextureFilenames, ref other._meshTextureFilenames);
        }

        internal bool EditorOverlay;
        protected Material SelectionMaterial()
        {
            var tint = EditorOverlay ? System.Drawing.Color.DeepSkyBlue : System.Drawing.Color.Blue;
            return new Material { Diffuse = tint, Emissive = tint };
        }

        public string meshDir = "";

		private string filename = "";

		protected Material[] _meshMaterials;

		protected string[] _meshTextureFilenames;

		protected Texture[] _meshTextures;

		private static readonly Dictionary<string, MeshFileStruct> _meshFileStructs = new Dictionary<string, MeshFileStruct>();

		private static List<RenderStruct> _renderList = new List<RenderStruct>();

		private static readonly Dictionary<string, Texture> _textures = new Dictionary<string, Texture>();

		public AABB bounding_box;

		public Sphere bounding_sphere;

		public Matrix last_matrix = MyMatrix.Zero;

		private static List<RenderStruct> _renderListA = new List<RenderStruct>();

        //   Если true — все меши, добавленные в очередь через Render(),
        //   помечаются как превью и рисуются последними с отключённым Z-тестом.
        //   Используется редактором для строительного превью, чтобы
        //   существующие дороги не «прогрызали» его в точке привязки.
        public static bool PreviewMode = false;

        private bool _isNear = MainForm.in_editor || !MainForm.thread_test;

        private static readonly Dictionary<string, byte> _missingTextures = new Dictionary<string, byte>();
        private static readonly Dictionary<string, byte> _missingModels = new Dictionary<string, byte>();

        // ★ Счётчики для диагностики рендера.
        public static int Stat_DrawCalls = 0;
        // Разные бортовые номера часто поставляются с полными копиями файлов.
        // Общая только геометрия. Пути текстур разрешаем в каталоге каждой модели.
        private static readonly ResourceCache<VehicleMeshCache.Geometry> geometryByContent = new ResourceCache<VehicleMeshCache.Geometry>();
        private static readonly ResourceCache<Texture> textureByContent = new ResourceCache<Texture>();
        private static readonly Dictionary<string, string> sharedModels = IndexShared(System.Windows.Forms.Application.StartupPath, "Models");
        private static readonly Dictionary<string, string> sharedTextures = IndexShared(System.Windows.Forms.Application.StartupPath, "Textures");
        private static Dictionary<string, string> mapModels, mapTextures;
        internal static void ReloadShared()
        {
            mapModels = CityPackage.Root == null ? null : IndexShared(CityPackage.Root, "Models");
            mapTextures = CityPackage.Root == null ? null : IndexShared(CityPackage.Root, "Textures");
        }
        private static int reusedGeometry, reusedTextures;
        public static string ReuseStats => "Shared geometry = " + reusedGeometry + ", shared textures = " + reusedTextures;

        private static Dictionary<string, string> IndexShared(string baseDir, string folder)
        {
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string root = Path.Combine(baseDir, @"Data\Shared\" + folder);
            if (!Directory.Exists(root)) return files;
            try
            {
                foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                {
                    string name = Path.GetFileName(file);
                    // При неоднозначном имени не подменяем ресурс случайным файлом.
                    files[name] = files.ContainsKey(name) ? null : file;
                }
            }
            catch (IOException) { files.Clear(); }
            catch (UnauthorizedAccessException) { files.Clear(); }
            return files;
        }

        private sealed class ResourceCache<T> where T : class
        {
            private readonly Dictionary<long, FileInfo> first = new Dictionary<long, FileInfo>();
            private readonly Dictionary<string, T> resources = new Dictionary<string, T>();

            private static string Digest(string filename)
            {
                using (var stream = File.OpenRead(filename))
                using (var hash = new System.Security.Cryptography.SHA256Managed())
                    return Convert.ToBase64String(hash.ComputeHash(stream));
            }

            // Не читаем уникальные файлы второй раз ради хеша.
            public bool Find(string path, out string key, out T value)
            {
                key = path;
                value = null;
                try
                {
                    var file = new FileInfo(path);
                    FileInfo original;
                    if (!first.TryGetValue(file.Length, out original))
                    {
                        first.Add(file.Length, file);
                        key = file.FullName;
                        return false;
                    }
                    T previous;
                    if (resources.TryGetValue(original.FullName, out previous))
                    {
                        var current = new FileInfo(original.FullName);
                        if (current.Exists && current.Length == file.Length && current.LastWriteTimeUtc == original.LastWriteTimeUtc)
                            resources[Digest(original.FullName)] = previous;
                        resources.Remove(original.FullName);
                    }
                    key = Digest(path);
                    return resources.TryGetValue(key, out value);
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }

            public void Add(string key, T value) { resources[key] = value; }
        }

        public static int Stat_TextureSwitches = 0;
        public static int Stat_MaterialSwitches = 0;
        public static int Stat_MeshSwitches = 0;
        public static int Stat_TransformSwitches = 0;

        public static void Stat_Reset()
        {
            Stat_DrawCalls = 0;
            Stat_TextureSwitches = 0;
            Stat_MaterialSwitches = 0;
            Stat_MeshSwitches = 0;
            Stat_TransformSwitches = 0;
        }

        public bool IsNear
		{
			get
			{
				return _isNear;
			}
			set
			{
				_isNear = value;
			}
		}

		public virtual void CreateMesh()
		{
            if (this is IFromFile)
            {
                filename = ((IFromFile)this).Filename;
                filename = meshDir + filename;
                if (CityPackage.Root != null && !Path.IsPathRooted(filename) && File.Exists(CityPackage.Data(filename)))
                    filename = CityPackage.Data(filename);
                string textureDir = meshDir;
                if (CityPackage.Root != null && string.IsNullOrEmpty(meshDir) && Path.IsPathRooted(filename))
                    textureDir = Path.GetDirectoryName(filename) + Path.DirectorySeparatorChar;
                var models = CityPackage.Root != null && filename.StartsWith(CityPackage.Root, StringComparison.OrdinalIgnoreCase) ? mapModels : sharedModels;
                string common;
                if (filename.IndexOf(@"Transport\", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    models.TryGetValue(Path.GetFileName(filename), out common) && common != null && !File.Exists(filename))
                {
                    filename = common;
                    textureDir = Path.GetDirectoryName(common) + Path.DirectorySeparatorChar;
                }


                MeshFileStruct cached;
                if (_meshFileStructs.TryGetValue(filename, out cached))
                {
                    _mesh = cached.mesh;
                    _meshMaterials = (Material[])cached.materials.Clone();
                    _meshTextures = (Texture[])cached.textures.Clone();
                    _meshTextureFilenames = (string[])cached.textureFilenames.Clone();
                    return;
                }
                if (!File.Exists(filename)) return;
                try
                {
                    if (new FileInfo(filename).Length == 0)
                    {
                        if (!_missingModels.ContainsKey(filename))
                        {
                            _missingModels[filename] = 0;
                            Logger.Log("MeshObject", "Ошибка загрузки файла: пустой файл — " + filename);
                        }
                        return;
                    }
                    string key;
                    VehicleMeshCache.Geometry geometry;
                    bool shared = geometryByContent.Find(filename, out key, out geometry);
                    if (!shared) geometry = VehicleMeshCache.Load(filename);
                    if (shared || geometry.Shared) reusedGeometry++;
                    _mesh = geometry.Mesh;
                    ExtendedMaterial[] materials = geometry.Materials;
					_meshMaterials = new Material[materials.Length];
					_meshTextures = new Texture[materials.Length];
					_meshTextureFilenames = new string[materials.Length];
					for (int i = 0; i < materials.Length; i++)
					{
						_meshMaterials[i] = materials[i].MaterialD3D;
						if (!string.IsNullOrEmpty(materials[i].TextureFileName))
						{
							_meshTextureFilenames[i] = textureDir + materials[i].TextureFileName;
							LoadTexture(i, _meshTextureFilenames[i]);
						}
					}
                    if (!shared)
                    {
                        geometryByContent.Add(key, geometry);
                    }
					MeshFileStruct meshFileStruct2 = default(MeshFileStruct);
					meshFileStruct2.filename = filename;
					meshFileStruct2.mesh = _mesh;
					meshFileStruct2.materials = (Material[])_meshMaterials.Clone();
					meshFileStruct2.textures = (Texture[])_meshTextures.Clone();
					meshFileStruct2.textureFilenames = (string[])_meshTextureFilenames.Clone();
					
					_meshFileStructs[filename] = meshFileStruct2;
					return;
				}
				catch (SlimDXException exception)
				{
                    if (!_missingModels.ContainsKey(filename))
                    {
                        _missingModels[filename] = 0;
                        Logger.LogException(exception, "Couldn't load model: " + filename);
                    }
                    return;
                }
			}
			if (!(this is ICustomCreation))
			{
				throw new Exception("Internal Error. The mesh object does not have information about building it's mesh.");
			}
			((ICustomCreation)this).CreateCustomMesh();
		}

        // ★ Кэш декодированных Bitmap до загрузки в D3D.
        private static readonly Dictionary<string, System.Drawing.Bitmap> _decodedBitmaps
            = new Dictionary<string, System.Drawing.Bitmap>();

        /// <summary>
        /// Пред-декодирование всех уникальных текстур модели — можно вызывать
        /// из фонового потока, так как GDI+ потокобезопасен для чтения файлов.
        /// </summary>
        // ★ Коллбэк для прогресс-бара: (загружено, всего).
        public delegate void PreloadProgressHandler(int done, int total);

        /// <summary>
        /// Синхронно декодирует все уникальные текстуры в память.
        /// Вызывается из главного потока — прогресс-бар будет двигаться.
        /// </summary>
        public static void PreloadTextures(List<string> filenames)
        {
            PreloadTextures(filenames, null);
        }

        /// <summary>
        /// Синхронная предзагрузка с коллбэком прогресса.
        /// Внутренний кэш _decodedBitmaps не требует блокировок, так как
        /// вызов теперь всегда идёт из одного (главного) потока.
        /// </summary>
        public static void PreloadTextures(List<string> filenames, PreloadProgressHandler onProgress)
        {
            if (filenames == null) return;
            int total = filenames.Count;
            int done = 0;

            foreach (string fn in filenames)
            {
                done++;

                if (!string.IsNullOrEmpty(fn) && !_decodedBitmaps.ContainsKey(fn))
                {
                    try
                    {
                        if (File.Exists(fn))
                        {
                            using (var orig = new System.Drawing.Bitmap(fn))
                            {
                                int w = orig.Width, h = orig.Height;
                                const int MAX = 512;
                                if (w > MAX || h > MAX)
                                {
                                    double k = Math.Min((double)MAX / w, (double)MAX / h);
                                    w = Math.Max(1, (int)(w * k));
                                    h = Math.Max(1, (int)(h * k));
                                    var small = new System.Drawing.Bitmap(w, h);
                                    using (var g = System.Drawing.Graphics.FromImage(small))
                                    {
                                        g.InterpolationMode = System.Drawing.Drawing2D
                                            .InterpolationMode.HighQualityBilinear;
                                        g.DrawImage(orig, 0, 0, w, h);
                                    }
                                    _decodedBitmaps[fn] = small;
                                }
                                else
                                {
                                    _decodedBitmaps[fn] = new System.Drawing.Bitmap(orig);
                                }
                            }
                        }
                    }
                    catch { /* некритично, загрузим из файла позже */ }
                }

                if (onProgress != null) onProgress(done, total);
            }
        }

        /// <summary>
        /// Обратная совместимость: старый вызов, без коллбэка.
        /// Работает синхронно (без ThreadPool).
        /// </summary>
        public static void PreloadTexturesAsync(List<string> filenames)
        {
            PreloadTextures(filenames, null);
        }

        protected void LoadTexture(int index, string filename)
		{
			string[] array = extraMeshDirs;
			foreach (string text in array)
			{
				if (File.Exists(text + filename))
				{
					filename = text + filename;
					break;
				}
			}
            string common;
            var textures = CityPackage.Root != null && filename.StartsWith(CityPackage.Root, StringComparison.OrdinalIgnoreCase) ? mapTextures : sharedTextures;
            if (filename.IndexOf(@"Transport\", StringComparison.OrdinalIgnoreCase) >= 0 &&
                textures.TryGetValue(Path.GetFileName(filename), out common) && common != null && !File.Exists(filename))
                filename = common;
            Texture cachedTexture;
            if (_textures.TryGetValue(filename, out cachedTexture))
            {
                _meshTextures[index] = cachedTexture;
                return;
            }
            if (_missingTextures.ContainsKey(filename))
                return;

            if (!File.Exists(filename))
            {
                _missingTextures[filename] = 0;
                // ★ Заменяем LogException на обычный Log. Это УБИРАЕТ генерацию 
                // стека вызовов, которая вешала игру на 20 секунд.
               // Logger.Log("MeshObject", "Texture file not found: " + filename);
                return;
            }


            // ★ Если битмап пред-декодирован — заливаем из памяти,
            //   иначе читаем с диска как раньше.
            string key;
            Texture tex;
            if (textureByContent.Find(filename, out key, out tex))
            {
                reusedTextures++;
                _meshTextures[index] = _textures[filename] = tex;
                return;
            }
            System.Drawing.Bitmap bmp;
            if (_decodedBitmaps.TryGetValue(filename, out bmp))
            {
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    ms.Seek(0, SeekOrigin.Begin);
                    tex = Texture.FromStream(MyDirect3D.device, ms);
                }
            }
            else
            {
                tex = Texture.FromFile(MyDirect3D.device, filename, -1, -1, -1, Usage.None,
                    Format.Unknown, Pool.Managed, Filter.Linear, Filter.Box, 0);
            }
            // ★ ГЕНЕРАЦИЯ МИП-УРОВНЕЙ ДЛЯ ДАЛЬНИХ ОБЪЕКТОВ
            // Это заставит Direct3D использовать сжатые (уменьшенные) копии текстуры для LOD
            try
            {
                tex.GenerateMipSublevels();
            }
            catch { }

            _meshTextures[index] = tex;
            _textures[filename] = tex;
            textureByContent.Add(key, tex);
        }

        public virtual Material AdjustMaterial(Material m)
        {
            return m;
        }
        protected void LoadTextureFromStream(int index, Stream stream)
		{
			Texture texture = null;
			try
			{
				texture = Texture.FromStream(MyDirect3D.device, stream);
			}
			catch (Exception exception)
			{
				Logger.LogException(exception, "LoadTextureFromStream");
				return;
			}
			texture.GenerateMipSublevels();
			_meshTextures[index] = texture;
		}

        public void Render()
        {
            if (this is ICustomCreation && _mesh == null)
            {
                ((ICustomCreation)this).CustomRender();
                return;
            }
            if (_meshMaterials == null) return;

            bool isPreview = PreviewMode;
            bool highlighted = MainForm.in_editor && this is Road road && road.DrawOnTop;

            try
            {
                int matricesCount = ((IMatrixObject)this).MatricesCount;
                for (int i = 0; i < matricesCount; i++)
                {
                    Matrix matrix = ((IMatrixObject)this).GetMatrix(i);
                    if (matrix == MyMatrix.Zero) continue;

                    for (int j = 0; j < _meshMaterials.Length; j++)
                    {
                        if (EditorSelected)
                        {
                            _renderList.Add(new RenderStruct(SelectionMaterial(), null, _mesh, j, matrix, isPreview));
                            continue;
                        }
                        Material mat = AdjustMaterial(_meshMaterials[j]);

                        if (mat.Diffuse.Alpha < 1f)
                            _renderListA.Add(new RenderStruct(mat, _meshTextures[j], _mesh, j, matrix, isPreview, highlighted));
                        else
                            _renderList.Add(new RenderStruct(mat, _meshTextures[j], _mesh, j, matrix, isPreview, highlighted));
                    }
                }
            }
            catch (Exception exception)
            {
                Logger.LogException(exception, "Render meshes");
            }
        }

        public static void RenderList()
        {
            try { _renderList.Sort(); }
            catch (Exception ex) { Logger.LogException(ex, "RenderList.Sort"); }

            Material lastMat = default(Material);
            bool hasMat = false;
            Texture lastTex = null;
            bool hasTex = false;
            Mesh lastMesh = null;
            bool zDisabled = false;   // ★

            foreach (RenderStruct render in _renderList)
            {
                // ★ Переключаем Z-тест под превью/обычные меши.
                if (render.isPreview && !zDisabled)
                {
                    MyDirect3D.device.SetRenderState(RenderState.ZEnable, false);
                    zDisabled = true;
                }
                else if (!render.isPreview && zDisabled)
                {
                    MyDirect3D.device.SetRenderState(RenderState.ZEnable, true);
                    zDisabled = false;
                }

                if (!hasMat || MaterialDiffer(render.material, lastMat))
                {
                    MyDirect3D.device.Material = render.material;
                    lastMat = render.material;
                    hasMat = true;
                    Stat_MaterialSwitches++;
                }

                if (!hasTex || !ReferenceEquals(render.texture, lastTex))
                {
                    MyDirect3D.device.SetTexture(0, render.texture);
                    lastTex = render.texture;
                    hasTex = true;
                    Stat_TextureSwitches++;
                }

                if (!ReferenceEquals(render.mesh, lastMesh))
                {
                    lastMesh = render.mesh;
                    Stat_MeshSwitches++;
                }

                MyDirect3D.device.SetTransform(TransformState.World, render.matrix);
                render.mesh.DrawSubset(render.subset);
                Stat_DrawCalls++;
            }

            // ★ Возвращаем Z-тест в исходное состояние.
            if (zDisabled)
                MyDirect3D.device.SetRenderState(RenderState.ZEnable, true);

            _renderList.Clear();
        }

        public static void RenderListA()
        {
            try { _renderListA.Sort(); }
            catch (Exception ex) { Logger.LogException(ex, "RenderListA.Sort"); }

            Material lastMat = default(Material);
            bool hasMat = false;
            Texture lastTex = null;
            bool hasTex = false;   // ★ то же самое
            Mesh lastMesh = null;

            bool zDisabled = false;

            foreach (RenderStruct render in _renderListA)
            {
                if (render.isPreview && !zDisabled)
                {
                    MyDirect3D.device.SetRenderState(RenderState.ZEnable, false);
                    zDisabled = true;
                }
                else if (!render.isPreview && zDisabled)
                {
                    MyDirect3D.device.SetRenderState(RenderState.ZEnable, true);
                    zDisabled = false;
                }
                if (!hasMat || MaterialDiffer(render.material, lastMat))
                {
                    MyDirect3D.device.Material = render.material;
                    lastMat = render.material;
                    hasMat = true;
                    Stat_MaterialSwitches++;
                }

                if (!hasTex || !ReferenceEquals(render.texture, lastTex))
                {
                    MyDirect3D.device.SetTexture(0, render.texture);
                    lastTex = render.texture;
                    hasTex = true;
                    Stat_TextureSwitches++;
                }

                if (!ReferenceEquals(render.mesh, lastMesh))
                {
                    lastMesh = render.mesh;
                    Stat_MeshSwitches++;
                }

                MyDirect3D.device.SetTransform(TransformState.World, render.matrix);
                render.mesh.DrawSubset(render.subset);
                Stat_DrawCalls++;
            }

            if (zDisabled)
                MyDirect3D.device.SetRenderState(RenderState.ZEnable, true);

            _renderListA.Clear();
        }

        /// <summary>
        /// Проверяет, отличаются ли материалы хоть по одному цвету.
        /// Иначе SetMaterial не нужен.
        /// </summary>
        private static bool MaterialDiffer(Material a, Material b)
        {
            if (a.Ambient.ToArgb() != b.Ambient.ToArgb()) return true;
            if (a.Diffuse.ToArgb() != b.Diffuse.ToArgb()) return true;
            if (a.Emissive.ToArgb() != b.Emissive.ToArgb()) return true;
            if (a.Specular.ToArgb() != b.Specular.ToArgb()) return true;
            if (a.Power != b.Power) return true;
            return false;
        }
    }
}
