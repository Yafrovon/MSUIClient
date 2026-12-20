using System.Numerics;
using static System.MathF;

namespace MSUIClient.Creator.Sketch;

public static partial class SketchWriter
{
    // Small contiguous palettes keep the vanilla view's local indices and the
    // model's absolute bone indices in agreement. Always reserve the original
    // piece and modifier bones first, including on crowded multi-seed casts.
    private readonly record struct FlowSkin(int First, int Count)
    {
        public uint Local => Count switch { 4 => 0x03020100, 3 => 0x00020100, 2 => 0x00000100, _ => 0 };
        public uint Global => Local + (uint)First * (Count switch
            { 4 => 0x01010101u, 3 => 0x00010101u, 2 => 0x00000101u, _ => 1u });

        public uint Weights(SketchPiece piece, Vertex vertex)
        {
            if (Count==1) return 255;
            Span<float> weights = stackalloc float[4];
            if (piece.Shape.Kind==SketchShapeKind.Torus)
            {
                // The inward half is rooted in the star. Move the crown and
                // shoulders separately, without tearing the tube cross section.
                Vector3 p = vertex.Position-piece.Place.Origin-piece.Place.Offset;
                float radius = Max(.001f,new Vector2(p.X,p.Y).Length());
                float rise = Clamp01(.5f+.5f*p.X/radius);
                rise *= rise*(3-2*rise);
                weights[0]=1-rise;
                float side = Clamp01(.5f+.5f*p.Y/radius);
                if (Count==2) weights[1]=rise;
                else if (Count==3) { weights[1]=rise*(1-side); weights[2]=rise*side; }
                else
                {
                    weights[1]=rise*(1-side)*(1-side);
                    weights[2]=rise*2*side*(1-side);
                    weights[3]=rise*side*side;
                }
            }
            else
            {
                // A warped phase field on the actual sphere. Adjacent regions
                // pass through the same crest at different times. Using the
                // rest normal keeps the weights continuous at the UV seam.
                Vector3 n = vertex.Normal;
                float phase = piece.Motion.FlowPhase;
                float x = n.X*Cos(phase)+n.Y*Sin(phase);
                float y = n.Y*Cos(phase)-n.X*Sin(phase);
                float a = 6*x+4*n.Z+1.4f*Sin(4*y-3*n.Z)+.72f*Cos(6*n.Z+3*x);
                float f = Count*(a/Tau-Floor(a/Tau));
                int k = (int)f;
                float t = f-k;
                t *= t*(3-2*t);
                weights.Clear();
                weights[k%Count]=1-t;
                weights[(k+1)%Count]=t;
            }
            // Quantise cumulative weights to guarantee a byte sum of 255.
            uint result=0;
            float sum=0;
            int previous=0;
            for(int j=0;j<Count;j++)
            {
                sum+=weights[j];
                int end=j==Count-1 ? 255 : (int)Round(255*Clamp01(sum));
                result|=(uint)(end-previous)<<(8*j);
                previous=end;
            }
            return result;
        }

        private static float Clamp01(float x) => Math.Clamp(x,0f,1f);
    }

    private static FlowSkin[] FlowSkins(SketchDoc doc,ref int nextBone)
    {
        var skins=doc.Pieces.Select((_,i)=>new FlowSkin(i+1,1)).ToArray();
        var moving=Enumerable.Range(0,doc.Pieces.Count).Where(i=>
            doc.Pieces[i].Motion.FlowStrength is >0 and <=1 &&
            doc.Pieces[i].Shape.Kind is SketchShapeKind.Sphere or SketchShapeKind.Torus)
            .OrderByDescending(i=>doc.Pieces[i].Shape.Kind==SketchShapeKind.Sphere).ToArray();
        int free=World.Units.M2Animator.MaxBones-nextBone;
        int remaining=Math.Min(moving.Length,free/2);
        foreach(int i in moving)
        {
            if (remaining<=0) break;
            int count=Math.Min(4,free-2*(remaining-1));
            skins[i]=new FlowSkin(nextBone,count);
            nextBone+=count;
            free-=count;
            remaining--;
        }
        return skins;
    }

    private static void WriteFlow(Blob b,SketchPiece piece,FlowSkin skin,short parent,
        BoneRecord[] bones,uint lengthMs)
    {
        if (skin.Count==1) return;
        bool arch=piece.Shape.Kind==SketchShapeKind.Torus;
        float phase=piece.Motion.FlowPhase, amount=piece.Motion.FlowStrength;
        Vector3 pivot=piece.Place.Origin+piece.Place.Offset;
        int steps=Math.Clamp((int)(lengthMs/40),2,600);
        var times=new uint[steps+1];
        var keys=new Vector3[steps+1];
        var turns=new Quaternion[steps+1];
        // Fit whole waves into the clip. Each child inherits the parent's
        // existing orientation, growth, spin and trajectory.
        float fast=Max(1,Round(lengthMs*.001f*(.93f+.21f*Sin(phase))));
        float slow=Max(1,Round(lengthMs*.001f*(.52f+.14f*Cos(phase))));
        for(int j=0;j<skin.Count;j++)
        {
            float lag=Tau*j/skin.Count;
            for(int k=0;k<=steps;k++)
            {
                times[k]=(uint)((long)lengthMs*k/steps);
                float angle=k==steps ? 0 : Tau*times[k]/lengthMs;
                float a=angle*fast+phase-lag, b2=angle*slow-phase+lag;
                float wave=a+.65f*Sin(b2);
                if (arch)
                {
                    keys[k]=j==0 ? Vector3.Zero : piece.Shape.Width*amount*new Vector3(
                        .32f*Sin(wave)+.12f*Sin(b2),.28f*Cos(wave),.23f*Sin(b2+.8f));
                }
                else
                {
                    float lift=.20f*Sin(wave)+.075f*Cos(b2);
                    keys[k]=Vector3.One*(1+amount*lift);
                    Vector3 axis=Vector3.Normalize(new Vector3(Cos(phase),Sin(phase),.7f));
                    turns[k]=Quaternion.CreateFromAxisAngle(axis,amount*(.17f*Cos(wave)+.075f*Sin(b2)));
                }
            }
            var track=WriteVectorTrack(b,times,keys);
            bones[skin.First+j]=new BoneRecord(0,parent,pivot,
                arch ? track : TrackRef.Absent, arch ? TrackRef.Absent : WriteQuaternionTrack(b,times,turns),
                arch ? TrackRef.Absent : track);
        }
    }
}
