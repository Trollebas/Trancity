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

		private struct RenderStruct : IComparable
		{
			public Material material;

			public Texture texture;

			public Mesh mesh;

			public int subset;

			public Matrix matrix;

			public RenderStruct(Material material, Texture texture, Mesh mesh, int subset, Matrix matrix)
			{
				this.material = material;
				this.texture = texture;
				this.mesh = mesh;
				this.subset = subset;
				this.matrix = matrix;
			}

			public int CompareTo(object obj)
			{
				if (!(obj is RenderStruct))
				{
					throw new ArgumentException();
				}
				RenderStruct renderStruct = this;
				RenderStruct renderStruct2 = (RenderStruct)obj;
				if (renderStruct.texture != renderStruct2.texture)
				{
					int num = ((renderStruct.texture != null) ? renderStruct.texture.GetHashCode() : 0);
					int num2 = ((renderStruct2.texture != null) ? renderStruct2.texture.GetHashCode() : 0);
					if (num != num2)
					{
						return num - num2;
					}
					return -1;
				}
				if (renderStruct.material != renderStruct2.material)
				{
					if (renderStruct.material.Ambient.ToArgb() != renderStruct2.material.Ambient.ToArgb())
					{
						return renderStruct.material.Ambient.ToArgb() - renderStruct2.material.Ambient.ToArgb();
					}
					if (renderStruct.material.Diffuse.ToArgb() != renderStruct2.material.Diffuse.ToArgb())
					{
						return renderStruct.material.Diffuse.ToArgb() - renderStruct2.material.Diffuse.ToArgb();
					}
					if (renderStruct.material.Emissive.ToArgb() != renderStruct2.material.Emissive.ToArgb())
					{
						return renderStruct.material.Emissive.ToArgb() - renderStruct2.material.Emissive.ToArgb();
					}
					if (renderStruct.material.Specular.ToArgb() != renderStruct2.material.Specular.ToArgb())
					{
						return renderStruct.material.Specular.ToArgb() - renderStruct2.material.Specular.ToArgb();
					}
					return Math.Sign(renderStruct.material.Specular.ToArgb() - renderStruct2.material.Specular.ToArgb());
				}
				_ = renderStruct.matrix != renderStruct2.matrix;
				return 0;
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

        public string meshDir = "";

		private string filename = "";

		protected Material[] _meshMaterials;

		protected string[] _meshTextureFilenames;

		protected Texture[] _meshTextures;

		private static ArrayList _meshFileStructs = new ArrayList();

		private static List<RenderStruct> _renderList = new List<RenderStruct>();

		protected static List<TextureFileStruct> _textureFileStructs = new List<TextureFileStruct>();

		public AABB bounding_box;

		public Sphere bounding_sphere;

		public Matrix last_matrix = MyMatrix.Zero;

		private static List<RenderStruct> _renderListA = new List<RenderStruct>();

		private bool _isNear = MainForm.in_editor || !MainForm.thread_test;

        private static readonly Dictionary<string, byte> _missingTextures = new Dictionary<string, byte>();
        private static readonly Dictionary<string, byte> _missingModels = new Dictionary<string, byte>();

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
				bool flag = false;
				foreach (MeshFileStruct meshFileStruct4 in _meshFileStructs)
				{
					if (!(meshFileStruct4.filename != filename))
					{
						_mesh = meshFileStruct4.mesh;
						_meshMaterials = (Material[])meshFileStruct4.materials.Clone();
						_meshTextures = (Texture[])meshFileStruct4.textures.Clone();
						_meshTextureFilenames = (string[])meshFileStruct4.textureFilenames.Clone();
						flag = true;
					}
				}
				if (flag)
				{
					return;
				}
				try
				{
					_mesh = Mesh.FromFile(MyDirect3D.device, filename, MeshFlags.SystemMemory);
					ExtendedMaterial[] materials = _mesh.GetMaterials();
					_meshMaterials = new Material[materials.Length];
					_meshTextures = new Texture[materials.Length];
					_meshTextureFilenames = new string[materials.Length];
					for (int i = 0; i < materials.Length; i++)
					{
						_meshMaterials[i] = materials[i].MaterialD3D;
						if (!string.IsNullOrEmpty(materials[i].TextureFileName))
						{
							_meshTextureFilenames[i] = meshDir + materials[i].TextureFileName;
							LoadTexture(i, _meshTextureFilenames[i]);
						}
					}
					_mesh.OptimizeInPlace(MeshOptimizeFlags.VertexCache | MeshOptimizeFlags.AttributeSort | MeshOptimizeFlags.Compact);
					MeshFileStruct meshFileStruct2 = default(MeshFileStruct);
					meshFileStruct2.filename = filename;
					meshFileStruct2.mesh = _mesh;
					meshFileStruct2.materials = (Material[])_meshMaterials.Clone();
					meshFileStruct2.textures = (Texture[])_meshTextures.Clone();
					meshFileStruct2.textureFilenames = (string[])_meshTextureFilenames.Clone();
					MeshFileStruct meshFileStruct3 = meshFileStruct2;
					_meshFileStructs.Add(meshFileStruct3);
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
        public static void PreloadTexturesAsync(List<string> filenames)
        {
            foreach (string fn in filenames)
            {
                if (string.IsNullOrEmpty(fn)) continue;
                if (_decodedBitmaps.ContainsKey(fn)) continue;

                try
                {
                    if (!File.Exists(fn)) continue;

                    // Декодируем в память — можно из любого потока.
                    // Ограничиваем размер 512x512, чтобы не тянуть 4K текстуры.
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
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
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
                catch { /* некритично, загрузим из файла позже */ }
            }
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
            if (!File.Exists(filename))
            {
                if (!_missingTextures.ContainsKey(filename))
                {
                    _missingTextures[filename] = 0;
                    Logger.LogException(new FileNotFoundException("Texture file not found!", filename));
                }
                return;
            }

            // Кэш уже загруженных в D3D
            for (int j = 0; j < _textureFileStructs.Count; j++)
            {
                if (string.Equals(filename, _textureFileStructs[j].filename))
                {
                    _meshTextures[index] = _textureFileStructs[j].texture;
                    return;
                }
            }

            // ★ Если битмап пред-декодирован — заливаем из памяти,
            //   иначе читаем с диска как раньше.
            Texture tex;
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
                tex = Texture.FromFile(MyDirect3D.device, filename, Usage.None, Pool.Default);
            }

            _meshTextures[index] = tex;
            TextureFileStruct tfs = default(TextureFileStruct);
            tfs.filename = filename;
            tfs.texture = tex;
            _textureFileStructs.Add(tfs);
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
			}
			else
			{
				if (_meshMaterials == null)
				{
					return;
				}
				try
				{
					int matricesCount = ((IMatrixObject)this).MatricesCount;
					for (int i = 0; i < matricesCount; i++)
					{
						Matrix matrix = ((IMatrixObject)this).GetMatrix(i);
						if (matrix == MyMatrix.Zero)
						{
							continue;
						}
                        for (int j = 0; j < _meshMaterials.Length; j++)
                        {
                            Material mat = AdjustMaterial(_meshMaterials[j]);

                            if (mat.Diffuse.Alpha < 1f)
                                _renderListA.Add(new RenderStruct(mat, _meshTextures[j], _mesh, j, matrix));
                            else
                                _renderList.Add(new RenderStruct(mat, _meshTextures[j], _mesh, j, matrix));
                        }
                    }
				}
				catch (Exception exception)
				{
					Logger.LogException(exception, "Render meshes");
				}
			}
		}

		public static void RenderList()
		{
			try
			{
				_renderList.Sort();
			}
			catch (Exception exception)
			{
				Logger.LogException(exception, "RenderList");
			}
			foreach (RenderStruct render in _renderList)
			{
				MyDirect3D.device.Material = render.material;
				MyDirect3D.device.SetTexture(0, render.texture);
				MyDirect3D.device.SetTransform(TransformState.World, render.matrix);
				render.mesh.DrawSubset(render.subset);
			}
			_renderList.Clear();
		}

		public static void RenderListA()
		{
			try
			{
				_renderListA.Sort();
			}
			catch (Exception exception)
			{
				Logger.LogException(exception, "RenderListA");
			}
			foreach (RenderStruct renderListum in _renderListA)
			{
				MyDirect3D.device.Material = renderListum.material;
				MyDirect3D.device.SetTexture(0, renderListum.texture);
				MyDirect3D.device.SetTransform(TransformState.World, renderListum.matrix);
				renderListum.mesh.DrawSubset(renderListum.subset);
			}
			_renderListA.Clear();
		}
	}
}
