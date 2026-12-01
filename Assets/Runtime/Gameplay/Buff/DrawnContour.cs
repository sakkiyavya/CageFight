using System.IO;
using UnityEngine;

internal sealed class DrawnContour
{
    internal Vector2[] points;
    internal byte[] indices;
    internal int tone;
    static DrawnContour[][] library;
    internal static DrawnContour[] Get(int id)
    {
        if(library!=null)return library[id];
        TextAsset baked=Resources.Load<TextAsset>("CombatStatus/DrawnContours");
        using(var reader=new BinaryReader(new MemoryStream(baked.bytes))){
            library=new DrawnContour[reader.ReadByte()][]; 
            for(int i=0;i<library.Length;i++){
                var layers=new DrawnContour[reader.ReadByte()];library[i]=layers;
                for(int j=0;j<layers.Length;j++){
                    var part=new DrawnContour();layers[j]=part;part.tone=reader.ReadByte();
                    int count=reader.ReadByte(),length=reader.ReadUInt16();part.points=new Vector2[count];
                    for(int k=0;k<count;k++)part.points[k]=new Vector2(reader.ReadInt16()/12800f-.45f,.90f-reader.ReadInt16()/12800f);
                    part.indices=reader.ReadBytes(length);
                }
            }
        }
        return library[id];
    }
}
