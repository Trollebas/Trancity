using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using SlimDX;
using SlimDX.Direct3D9;
using Engine;

namespace Common
{
    // Общая геометрия живёт только в памяти. Материалы остаются у каждой модели.
    internal static class VehicleMeshCache
    {
        internal sealed class Geometry
        {
            public Mesh Mesh;
            public ExtendedMaterial[] Materials;

            public bool Shared;
        }

        private static readonly Dictionary<string, Mesh> firstByShape = new Dictionary<string, Mesh>();
        private static readonly Dictionary<string, Mesh> buffers = new Dictionary<string, Mesh>();
        private static readonly byte[] chunk = new byte[65536];

        internal static Geometry Load(string path)
        {
            var mesh = Mesh.FromFile(MyDirect3D.device, path, MeshFlags.Managed);
            try
            {
                var geometry = new Geometry { Mesh = mesh, Materials = mesh.GetMaterials() };
                mesh.OptimizeInPlace(MeshOptimizeFlags.VertexCache | MeshOptimizeFlags.AttributeSort | MeshOptimizeFlags.Compact);
                if ((int)mesh.VertexFormat == 0) return geometry;

                // Для уникальной формы не читаем буферы обратно с устройства.
                string shape = mesh.FaceCount + ":" + mesh.VertexCount + ":" + (int)mesh.VertexFormat
                    + ":" + (int)(mesh.CreationOptions & MeshFlags.Use32Bit) + ":" + geometry.Materials.Length;
                Mesh previous;
                if (!firstByShape.TryGetValue(shape, out previous))
                {
                    firstByShape.Add(shape, mesh);
                    return geometry;
                }
                if (previous != null)
                {
                    buffers[shape + Digest(previous)] = previous;
                    firstByShape[shape] = null;
                }
                string key = shape + Digest(mesh);
                if (buffers.TryGetValue(key, out previous))
                {
                    geometry.Mesh = previous;
                    geometry.Shared = true;
                    mesh.Dispose();
                }
                else buffers.Add(key, mesh);
                return geometry;
            }
            catch { mesh.Dispose(); throw; }
        }

        private static string Digest(Mesh mesh)
        {
            using (var hash = new SHA256Managed())
            using (var sink = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write))
            using (var writer = new BinaryWriter(sink))
            {
                var ranges = mesh.GetAttributeTable();
                writer.Write(ranges.Length);
                foreach (var range in ranges)
                {
                    writer.Write(range.AttribId);
                    writer.Write(range.FaceStart);
                    writer.Write(range.FaceCount);
                    writer.Write(range.VertexStart);
                    writer.Write(range.VertexCount);
                }
                using (var data = mesh.LockVertexBuffer(LockFlags.ReadOnly))
                    try { Append(data, sink); } finally { mesh.UnlockVertexBuffer(); }
                using (var data = mesh.LockIndexBuffer(LockFlags.ReadOnly))
                    try { Append(data, sink); } finally { mesh.UnlockIndexBuffer(); }
                using (var data = mesh.LockAttributeBuffer(LockFlags.ReadOnly))
                    try { Append(data, sink); } finally { mesh.UnlockAttributeBuffer(); }
                sink.FlushFinalBlock();
                return Convert.ToBase64String(hash.Hash);
            }
        }

        private static void Append(DataStream data, Stream sink)
        {
            int read;
            while ((read = data.Read(chunk, 0, chunk.Length)) > 0) sink.Write(chunk, 0, read);
        }
    }
}