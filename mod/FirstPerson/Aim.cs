using System;
namespace FirstPerson
{
    /// <summary>三点一线：照门和准星都落在画面正中。只算数，不依赖游戏。坐标以枪根节点为原点，米，x 朝右、y 朝上、z 朝枪口。</summary>
    public static class Aim
    {
        public struct Sight { public float X, RearY, RearZ, FrontY, FrontZ, Eye; /* Eye：照门离眼睛多远 */ public Sight(float rearY, float rearZ, float frontY, float frontZ, float eye, float x = 0) { X = x; RearY = rearY; RearZ = rearZ; FrontY = frontY; FrontZ = frontZ; Eye = eye; } }

        /// <summary>枪要低头几度。装了瞄具就不低头，镜片由第一人称模组自己对正。</summary>
        public static float Pitch(Sight s, bool scoped) => scoped ? 0 : (float)(Math.Atan2(s.FrontY - s.RearY, s.FrontZ - s.RearZ) * 180 / Math.PI);
        /// <summary>枪根该在镜头前哪里，减掉第一人称模组自己的固定偏移 (bx,by,bz)，就是要填的 adsPosition。</summary>
        public static float[] Place(Sight s, float pitch, float bx, float by, float bz)
        {
            double a = pitch * Math.PI / 180, c = Math.Cos(a), n = Math.Sin(a);
            return new[] { -s.X - bx, (float)-(s.RearY * c - s.RearZ * n) - by, (float)(s.Eye - (s.RearY * n + s.RearZ * c)) - bz };
        }
    }
}
