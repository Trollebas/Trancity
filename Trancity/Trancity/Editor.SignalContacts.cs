using Common;
using SlimDX;
using System.IO;
using System.Windows.Forms;

namespace Trancity
{
    public partial class Editor
    {
        private sealed class ContactMarker : MeshObject, MeshObject.IFromFile
        {
            public string Filename { get; }
            public int MatricesCount => 1;
            public Matrix MatrixValue;
            public Matrix GetMatrix(int index) => MatrixValue;

            public ContactMarker(string file)
            {
                Filename = file;
                meshDir = Path.Combine(Application.StartupPath, @"Data\Objects\Signal_control\");
                if (File.Exists(meshDir + file)) CreateMesh();
            }
        }

        private ContactMarker positiveContact, negativeContact;

        private void RenderSignalContacts()
        {
            if (мир?.сигнальныеСистемы == null) return;
            foreach (var system in мир.сигнальныеСистемы)
            {
                if (system == null) continue;
                foreach (var contact in system.элементы)
                {
                    if (contact?.дорога == null) continue;
                    var marker = contact.минус
                        ? negativeContact ?? (negativeContact = new ContactMarker("minus.x"))
                        : positiveContact ?? (positiveContact = new ContactMarker("plus.x"));
                    var road = contact.дорога;
                    double distance = contact.расстояние;
                    var p = road.НайтиКоординаты(distance, 0.0);
                    marker.MatrixValue = Matrix.RotationY(-(float)road.НайтиНаправление(distance))
                        * Matrix.Translation((float)p.x, (float)road.НайтиВысоту(distance) + 0.2f, (float)p.y);
                    marker.Render();
                }
            }
        }
    }
}
