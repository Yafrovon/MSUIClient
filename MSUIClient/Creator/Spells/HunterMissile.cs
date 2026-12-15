using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using MSUIClient.Formats;
using MSUIClient.World.Units;

namespace MSUIClient.Creator.Spells;

/// <summary>Build 5875 starts its missile at the actor. Animate the cloned
/// effect from the tip back to the native path at the reference distance.</summary>
public static class HunterMissile
{
    public static string Donor(SpellFlightPath path) => SpellMissileLaw.IsBow(path)
        ? @"Spells\ArcaneShot_Missile.m2" : @"Spells\Fireball_Missile_Low.m2";

    public static byte[]? Bake(byte[] source, SpellFlightPath path, float speed)
    {
        if (!SpellMissileLaw.IsHunter(path) || !float.IsFinite(speed) || speed <= 0) return null;
        bool bow = SpellMissileLaw.IsBow(path);
        int bones = bow ? 7 : 9, clips = bow ? 2 : 1;
        int Read(int at) => BinaryPrimitives.ReadInt32LittleEndian(source.AsSpan(at));
        if (source.Length < 324 || !source.AsSpan(0, 4).SequenceEqual("MD20"u8) ||
            Read(4) != 256 || Read(28) != clips || Read(52) != bones) return null;
        int seq = Read(32), root = Read(56);
        if (seq < 324 || seq > source.Length - clips * 68 || root < 324 || root > source.Length - bones * 108 ||
            Read(seq + 4) != 3333 || Read(seq + 8) != (bow ? 3500 : 4333) || Read(seq + 16) != 0 ||
            Read(root + 4) != (bow ? 0 : 0x200) || Read(root + 32) != 0) return null;
        var model = M2Reader.Parse(source);
        if (model?.Name != (bow ? "ArcaneShot_Missile" : "Fireball_Missile_Low") || model.Bones.Count != bones ||
            model.Bones[0].ParentBone != -1) return null;
        if (bow ? model.Bones.Skip(1).Take(5).Any(b => b.ParentBone != -1) || model.Bones[6].ParentBone != 1
                : model.Bones.Skip(1).Any(b => b.ParentBone != 0)) return null;
        if (Read(seq) != 0 || SpellEffectPlaybackLaw.Resolve(model, missile: true).SequenceIndex != clips - 1) return null;
        if (bow && (Read(36) != 145 || Read(seq + 68) != SpellEffectPlaybackLaw.InFlightAnimationId ||
            Read(seq + 72) != 3667 || Read(seq + 76) != 3833 || Read(seq + 84) != 0)) return null;

        // A linear correction spread over the flight keeps the visible point on
        // the same line as the projection. The native release socket is estimated
        // from the 5875 human reference. Raw M2 space is forward, left, up.
        var tip = SpellMissileLaw.ProjectionOffset(path) + Vector3.Transform(
            Vector3.UnitX * SpellMissileLaw.ProjectionTip(path), SpellMissileLaw.StockAim(path));
        var offset = tip - new Vector3(.58f, 0, .85f);
        int duration = (int)Math.Clamp(MathF.Round(1000 * (SpellMissileLaw.StockAimRange - .58f) / speed), 1, 6500);

        // Append aligned data so every existing texture and emitter offset survives.
        int range = (source.Length + 15) & ~15;
        int times = range + 16, keys = times + 16, name = keys + 32;
        byte[] tag = Encoding.ASCII.GetBytes((bow ? SpellMissileLaw.BowMissile : SpellMissileLaw.RifleMissile) + "\0");
        var result = new byte[(name + tag.Length + 15) & ~15];
        source.CopyTo(result, 0);
        void Put(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(at), value);
        Put(8, tag.Length);
        Put(12, name);
        tag.CopyTo(result, name);
        int start = Read(seq + 4);
        Put(seq + 8, start + 6500);
        Put(seq + 16, 1); // hold zero instead of replaying the launch on long flights
        if (bow)
        {
            // 5875 dips early on Arcane Shot's separate InFlight clip. Expose
            // only Stand, as on the rifle. Keep the second record and its
            // track ranges in place so MSUI can still play the original loop.
            Put(28, 1);
            Put(36, 1);
            // Arcane Shot's five independent roots can ride its idle bone 0.
            // Leave the existing child of bone 1 and the donor tracks intact.
            Put(root + 4, 0x200);
            for (int i = 1; i <= 5; i++)
                BinaryPrimitives.WriteInt16LittleEndian(result.AsSpan(root + i * 108 + 8), 0);
        }
        int track = root + 12;
        Put(track, unchecked((int)0xffff0001)); // linear, local sequence
        Put(track + 4, clips);
        Put(track + 8, range);
        Put(track + 12, 2);
        Put(track + 16, times);
        Put(track + 20, 2);
        Put(track + 24, keys);
        Put(range + 4, 1);
        if (bow) { Put(range + 8, 1); Put(range + 12, 1); }
        Put(times, start);
        Put(times + 4, start + duration);
        Put(keys, BitConverter.SingleToInt32Bits(offset.X));
        Put(keys + 4, BitConverter.SingleToInt32Bits(offset.Y));
        Put(keys + 8, BitConverter.SingleToInt32Bits(offset.Z));
        return result;
    }
}
