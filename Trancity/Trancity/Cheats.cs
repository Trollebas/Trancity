using System;

namespace Trancity
{
    public class Cheats
    {
        public static bool limited;

        // ★ Не readonly: при сетевой игре пересоздаётся с общим seed'ом,
        //   чтобы у хоста и клиента ПС спавнился идентично.
        public static Random _random = new Random();

        /// <summary>
        /// Пересоздаёт генератор с заданным seed'ом. Вызывается ОДИН РАЗ
        /// до ДобавитьТранспорт — иначе мир уже наполовину сгенерирован.
        /// </summary>
        public static void SeedRandom(int seed)
        {
            _random = new Random(seed);
        }
    }
}