using F=Unilacrum.SnapshotField;

namespace Unilacrum.Prefabs;

internal sealed partial class AvatarPlayback
{
    internal const string WeightedKeys="mofuRunWeightedKeys";

    // Unilacrum player keys contain two unweighted slopes. Sample a weighted
    // cubic using the same frame boundaries as the package's .anim importer.
    internal static F SampleWeightedKeys(List<AnimatorKey> keys,float rate)
    {
        if(!float.IsFinite(rate) || rate<=0)throw new InvalidDataException("Invalid weighted curve sample rate");
        return F.Scalar("keys","float4[]",Pack(Resample(keys,rate)));
    }

    // Keep the original keys for subsequent MA remaps. Each little-endian
    // record extends the four player floats with tangent and weight data.
    internal static F PackWeightedKeys(IReadOnlyList<AnimatorKey> keys)
    {
        var bytes=new byte[checked(keys.Count*32)];
        using var writer=new BinaryWriter(new MemoryStream(bytes));
        foreach(var k in keys)
        {
            writer.Write((float)k.Time);
            writer.Write(k.Value);
            writer.Write(k.InSlope);
            writer.Write(k.OutSlope);
            writer.Write(k.TangentMode);
            writer.Write((int)k.Weights);
            writer.Write(k.InWeight);
            writer.Write(k.OutWeight);
        }
        return F.Scalar(WeightedKeys,"WeightedKeyframe[]",bytes);
    }

    internal static IEnumerable<AnimatorKey> UnpackWeightedKeys(F data)
    {
        var raw=data.GetValue<ReadOnlyMemory<byte>>();
        if(raw.Length==0 || raw.Length%32!=0 || raw.Length>32_000_000)
            throw new InvalidDataException("Invalid weighted animation data");
        using var reader=new BinaryReader(new MemoryStream(raw.ToArray()));
        double last=double.NegativeInfinity;
        for(int i=0;i<raw.Length;i+=32)
        {
            var key=new AnimatorKey(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),
                reader.ReadInt32(),(CurveWeights)reader.ReadInt32(),reader.ReadSingle(),reader.ReadSingle());
            if(key.Time<last)throw new InvalidDataException("Unordered weighted curve");
            last=key.Time;
            yield return key;
        }
    }
}
