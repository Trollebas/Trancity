using Common;
using Engine;
using SlimDX;
using System.Collections.Generic;

namespace Trancity
{
    /// <summary>
    /// ★ Immutable-снапшот мира для отрисовки.
    ///   MainThread строит его из текущего состояния, RenderThread рисует
    ///   по нему. Пока RenderThread читает, MainThread может менять мир —
    ///   они работают с разными объектами.
    /// </summary>
    public class RenderSnapshot
    {
        public class MeshDraw
        {
            public MeshObject Mesh;
            public Matrix Matrix;

            // Материал/текстура — если они меняются на лету. Иначе — можно
            // читать прямо из MeshObject в момент отрисовки.
        }

        public List<MeshDraw> OpaqueMeshes = new List<MeshDraw>();
        public List<MeshDraw> AlphaMeshes = new List<MeshDraw>();

        public Double3DPoint CameraPos;
        public DoublePoint CameraRot;
        public int ViewportIndex;

        public double WorldTime;
        public int ShowTransportInfo;
        public int ShowTime;
        public int ShowDebug;

        // ★ Здесь можно добавить теги: планеты, земля, skybox.
        //   Но для первой итерации ограничимся транспортами и остановками.
    }
}