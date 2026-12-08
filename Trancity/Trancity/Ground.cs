using Common;
using Engine;
using SlimDX;
using SlimDX.Direct3D9;
using System;

namespace Trancity
{
    public class Ground : MeshObject, MeshObject.IFromFile, IMatrixObject
    {
        public static int grid_step = 21;
        public static int grid_size = 300;

        public string Filename => "ground.x";

        // ★ 1 дальняя плитка + 36 ближних (6x6) = 37 плиток
        public int MatricesCount => MyDirect3D.карта ? 0 : 37;

        public Matrix GetMatrix(int index)
        {
            DoublePoint xZPoint = MyDirect3D.Camera_Position.XZPoint;

            if (index == 0)
            {
                // ★ ДАЛЬНЯЯ ПЛИТКА
                float farSize = Math.Max(5000f, GameSettings.RenderDistance * 3.0f);
                float farScale = (farSize / 500.0f) * 0.5f;

                // Привязываем к сетке 500м, чтобы она не "плавала"
                float snapX = (float)Math.Floor(xZPoint.x / 500.0) * 500.0f;
                float snapZ = (float)Math.Floor(xZPoint.y / 500.0) * 500.0f;

                // ★ ОГРОМНОЕ смещение вниз (-15.0f). Это на 100% уберет Z-fighting с ближними плитками.
                // На такой дистанции разница в 15 метров не заметна глазу, но видеокарта ее отлично видит.
                return Matrix.Scaling(farScale, 1f, farScale)
                     * Matrix.Translation(snapX, -15.0f, snapZ);
            }
            else
            {
                // ★ БЛИЖНИЕ ПЛИТКИ (сетка 6x6)
                int innerIndex = index - 1;
                int gridX = innerIndex % 6;
                int gridZ = innerIndex / 6;

                float snapX = (float)Math.Floor(xZPoint.x / 500.0) * 500.0f;
                float snapZ = (float)Math.Floor(xZPoint.y / 500.0) * 500.0f;

                // Центрируем сетку 6x6 (3000м x 3000м) вокруг игрока
                float posX = snapX - 1500.0f + (gridX * 500.0f);
                float posZ = snapZ - 1500.0f + (gridZ * 500.0f);

                // ★ КАЖДАЯ ПЛИТКА ЧУТЬ НИЖЕ ПРЕДЫДУЩЕЙ.
                // Это микро-смещение (0.01f) спасает от мерцания краев плиток между собой.
                float yOffset = -0.1f - (innerIndex * 0.01f);

                return Matrix.Scaling(0.5f, 1f, 0.5f)
                     * Matrix.Translation(posX, yOffset, posZ);
            }
        }

        public double GetHeight(DoublePoint pos) => -0.1;

        // ★ Единственное переопределение — модуляция яркости материала.
        //  Базовый Render() сам вызовет этот метод.
        // public override Material AdjustMaterial(Material m)
        // {
        //     float l = MyDirect3D.light_intency;
        //     if (l < 0f) l = 0f;
        //     if (l > 1f) l = 1f;
        // 
        //     float dr = m.Diffuse.Red;
        //     float dg = m.Diffuse.Green;
        //     float db = m.Diffuse.Blue;
        // 
        //     float ar = m.Ambient.Red;
        //     float ag = m.Ambient.Green;
        //     float ab = m.Ambient.Blue;
        // 
        //     Material res = new Material();
        // 
        //     // Модулируем Diffuse
        //     Color4 d = new Color4();
        //     d.Red = dr * l;
        //     d.Green = dg * l;
        //     d.Blue = db * l;
        //     d.Alpha = 1f;
        //     res.Diffuse = d;
        // 
        //     // Модулируем Ambient (вместо обнуления)
        //     Color4 a = new Color4();
        //     a.Red = ar * l;
        //     a.Green = ag * l;
        //     a.Blue = ab * l;
        //     a.Alpha = 1f;
        //     res.Ambient = a;
        // 
        //     Color4 zero = new Color4();
        //     zero.Red = 0f;
        //     zero.Green = 0f;
        //     zero.Blue = 0f;
        //     zero.Alpha = 1f;
        // 
        //     res.Emissive = zero;
        //     res.Specular = zero;
        //     res.Power = 0f;
        // 
        //     if (Environment.TickCount - _dbgTick > 1000)
        //     {
        //         _dbgTick = Environment.TickCount;
        //         Logger.Log("Ground.Adjust.Out",
        //             "l=" + l.ToString("0.00") +
        //             " D=" + res.Diffuse.Red.ToString("0.00") + "," +
        //                     res.Diffuse.Green.ToString("0.00") + "," +
        //                     res.Diffuse.Blue.ToString("0.00") +
        //             " E=" + res.Emissive.Red.ToString("0.00") + "," +
        //                     res.Emissive.Green.ToString("0.00") + "," +
        //                     res.Emissive.Blue.ToString("0.00"));
        //     }
        //     return res;
        // }

        // public override Material AdjustMaterial(Material m)
        // {
        //     float l = MyDirect3D.light_intency;
        //     if (l < 0f) l = 0f;
        //     if (l > 1f) l = 1f;
        //
        //     Material res = new Material();
        //
        //     // Модулируем только Diffuse.
        //     res.Diffuse = new Color4(
        //         m.Diffuse.Red * l,
        //         m.Diffuse.Green * l,
        //         m.Diffuse.Blue * l,
        //         1f);
        //
        //     // Material.Ambient должен быть 0, чтобы не было двойного освещения.
        //     // Глобальный ambient уже умножается на light_intency в Game.cs.
        //     Color4 zero = new Color4(0f, 0f, 0f, 1f);
        //     res.Ambient = zero;
        //     res.Emissive = zero;
        //     res.Specular = zero;
        //     res.Power = 0f;
        //     if (Environment.TickCount - _dbgTick > 1000)
        //             {
        //                 _dbgTick = Environment.TickCount;
        //                 Logger.Log("Ground.Adjust.Out",
        //                     "l=" + l.ToString("0.00") +
        //                     " D=" + res.Diffuse.Red.ToString("0.00") + "," +
        //                             res.Diffuse.Green.ToString("0.00") + "," +
        //                             res.Diffuse.Blue.ToString("0.00") +
        //                     " E=" + res.Emissive.Red.ToString("0.00") + "," +
        //                             res.Emissive.Green.ToString("0.00") + "," +
        //                             res.Emissive.Blue.ToString("0.00"));
        //             }
        //
        //         return res;
        // }

        // попытка №3
        // public override Material AdjustMaterial(Material m)
        // {
        //     float l = MyDirect3D.light_intency;
        //     if (l < 0f) l = 0f;
        //     if (l > 1f) l = 1f;
        //
        //     // ★ НОРМАЛИЗАЦИЯ: Если днём light_intency не доходит до 1.0,
        //     // делите на это значение, чтобы получить полноценную яркость.
        //     // Например, если в 07:30 l = 0.7, то l / 0.7 = 1.0.
        //     float max_day_intensity = 0.7f; // Подберите это значение под вашу игру
        //     l = Math.Min(1.0f, l / max_day_intensity);
        //
        //     Material res = new Material();
        //
        //     // Модулируем Diffuse
        //     res.Diffuse = new Color4(
        //         m.Diffuse.Red * l,
        //         m.Diffuse.Green * l,
        //         m.Diffuse.Blue * l,
        //         1f);
        //
        //     // Модулируем Ambient (возвращаем, как было в "близком" варианте)
        //     res.Ambient = new Color4(
        //         m.Ambient.Red * l,
        //         m.Ambient.Green * l,
        //         m.Ambient.Blue * l,
        //         1f);
        //
        //     res.Emissive = new Color4(0f, 0f, 0f, 1f);
        //     res.Specular = new Color4(0f, 0f, 0f, 1f);
        //     res.Power = 0f;
        //     if (Environment.TickCount - _dbgTick > 1000)
        //                      {
        //                          _dbgTick = Environment.TickCount;
        //                          Logger.Log("Ground.Adjust.Out",
        //                              "l=" + l.ToString("0.00") +
        //                              " D=" + res.Diffuse.Red.ToString("0.00") + "," +
        //                                      res.Diffuse.Green.ToString("0.00") + "," +
        //                                      res.Diffuse.Blue.ToString("0.00") +
        //                              " E=" + res.Emissive.Red.ToString("0.00") + "," +
        //                                      res.Emissive.Green.ToString("0.00") + "," +
        //                                      res.Emissive.Blue.ToString("0.00"));
        //                      }
        //         return res;
        // }

       // public override Material AdjustMaterial(Material m)
       // {
       //     float l = MyDirect3D.light_intency;
       //     if (l < 0f) l = 0f;
       //     if (l > 1f) l = 1f;
       //
       //     // Буст-кривая: l=1.0 → 1.0, l=0 → 0, середина приподнята.
       //     float lb = (float)Math.Pow(l, 0.5);
       //
       //     Material res = new Material();
       //
       //     // Только Diffuse. Ambient = 0 — глобальный уже даёт фон.
       //     res.Diffuse = new Color4(
       //         m.Diffuse.Red * lb,
       //         m.Diffuse.Green * lb,
       //         m.Diffuse.Blue * lb,
       //         1f);
       //
       //     Color4 zero = new Color4(0f, 0f, 0f, 1f);
       //     res.Ambient = zero;
       //     res.Emissive = zero;
       //     res.Specular = zero;
       //     res.Power = 0f;
       //
       //     return res;
       // }
    }
}