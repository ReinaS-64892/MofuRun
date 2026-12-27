using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Unilacrum;
using Unilacrum.AssetBundle;
using Unilacrum.Yaml;
using static System.Buffers.Binary.BinaryPrimitives;
using static MofuRun.PlaybackFields;
using F=Unilacrum.SnapshotField;
using V=Unilacrum.ComponentValue;
using PlayerField=Unilacrum.AssetBundle.TypeTree.PlayerField;
using Kind=Unilacrum.Yaml.Wire.Node.KindOneofCase;

namespace MofuRun;

internal sealed partial class SceneBinding
{
    // An Avatar may describe more nodes than the prefab contains.
    // Keep its binding tables and poses, even on a stripped hierarchy.
    static void BindAvatarAsset(SceneNode node,string file,long id,bool cull)
    {
        using var input=File.OpenRead(file);
        Span<byte> header=stackalloc byte[5];
        try
        {
            V data;
            if(input.Read(header)==header.Length&&header.SequenceEqual("%YAML"u8))
            {
                input.Position=0;
                var doc=UnityYamlFile.Read(input).Documents.SingleOrDefault(d=>d.FileId==id && d.ClassId==90)
                    ?? throw new InvalidDataException("Missing Avatar subasset");
                data=V.FromDocument(YamlProtobuf.ToDocument(doc))["Avatar"];
            }
            else data=SerializedAsset.Read(input,id,90).Fields;
            var rig=new ObjectSnapshot("Animator.avatar","Avatar",TypeTree.AvatarFields.Select(f=>AvatarField(f,data[f.Name])));
            var description=rig["m_HumanDescription"].Children;
            var name=rig["m_Name"].GetValue<string>();
            if(description.Rows("m_Human").Count==0)
                node.GenericAvatar=new SceneGenericAvatar(name,description.TextOf("m_RootMotionBoneName"),cull);
            else node.HumanoidAvatar=HumanAvatar(rig,name,cull);
            if(node.Parent==null && !node.Snapshots.ContainsKey(rig.Key))node.AddSnapshot(rig);
        }
        catch(Exception ex)
        {
            throw new InvalidDataException($"Reading Avatar {file} ({id}): {ex.Message}",ex);
        }
    }

    static F AvatarField(PlayerField spec,V value)
    {
        var name=spec.Name;
        var source=spec.Source;
        if(spec.Element is {} item)
        {
            IEnumerable<F> Entries()
            {
                if(source=="map" && value.Kind==Kind.Mapping)
                {
                    foreach(var pair in value.Entries)
                        yield return Row("pair",AvatarField(item.Members[0],pair.Key),AvatarField(item.Members[1],pair.Value));
                }
                else if(value.Kind==Kind.Scalar && item.Source is "int" or "uint")
                {
                    var bytes=Convert.FromHexString(value.Scalar);
                    if(bytes.Length%4!=0)throw new InvalidDataException("Invalid Avatar integer array "+name);
                    for(int i=0;i<bytes.Length;i+=4)
                        yield return item.Source=="uint"?F.Scalar(item.Name,"uint",ReadUInt32LittleEndian(bytes.AsSpan(i))):
                            I(item.Name,ReadInt32LittleEndian(bytes.AsSpan(i)));
                }
                else foreach(var entry in Items(value))yield return AvatarField(item,entry);
            }
            return F.Group(name,source,Entries(),item.Source);
        }
        if(spec.Members.Length!=0)return F.Group(name,source,spec.Members.Select(f=>AvatarField(f,value[f.Name])));
        return source switch
        {
            "string"=>S(name,value.Scalar),
            "bool"=>B(name,ReadBool(value)),
            "int"=>I(name,int.Parse(value.Scalar,Invariant)),
            "uint"=>F.Scalar(name,source,uint.Parse(value.Scalar,Invariant)),
            "float"=>N(name,float.Parse(value.Scalar,Invariant)),
            _=>throw new NotSupportedException($"Unsupported Avatar.{name} ({source})")
        };
    }

    static SceneHumanoidAvatar HumanAvatar(ObjectSnapshot rig,string name,bool cull)
    {
        static Vector3 Vector(F f)=>new(f.Children.FloatOf("x"),f.Children.FloatOf("y"),f.Children.FloatOf("z"));
        static Quaternion Rotation(F f)=>new(Vector(f),f.Children.FloatOf("w"));
        var description=rig["m_HumanDescription"].Children;
        var human=description.Rows("m_Human").Select(b=>
        {
            var limit=b["m_Limit"];
            return new SceneHumanBone(b.Children.TextOf("m_BoneName"),b.Children.TextOf("m_HumanName"),
                !limit.Children.FlagOf("m_Modified"),Vector(limit["m_Min"]),Vector(limit["m_Max"]),
                Vector(limit["m_Value"]),limit.Children.FloatOf("m_Length"));
        });
        var skeleton=description.Rows("m_Skeleton").Select(b=>new SceneSkeletonBone(b.Children.TextOf("m_Name"),
            Vector(b["m_Position"]),Rotation(b["m_Rotation"]),Vector(b["m_Scale"]),b.Children.TextOf("m_ParentName")));
        var model=new SceneHumanDescription(human,skeleton,description.FloatOf("m_ArmTwist"),
            description.FloatOf("m_ForeArmTwist"),description.FloatOf("m_UpperLegTwist"),description.FloatOf("m_LegTwist"),
            description.FloatOf("m_ArmStretch"),description.FloatOf("m_LegStretch"),description.FloatOf("m_FeetSpacing"),
            description.FlagOf("m_HasTranslationDoF"));
        var pose=rig["m_Avatar"]["m_DefaultPose"]["data"]["m_X"].Children;
        if(pose.Count==model.Skeleton.Count)
            for(int i=0;i<pose.Count;i++)
            {
                var bone=model.Skeleton[i];
                model.Data.DefaultPose.Add(new SceneSkeletonBone(bone.Name,Vector(pose[i]["t"]),Rotation(pose[i]["q"]),
                    Vector(pose[i]["s"]),bone.ParentName).Data);
            }
        return model.CreateAvatar(name,cull,description.FlagOf("m_HasExtraRoot"),description.FloatOf("m_GlobalScale"),
            description.FlagOf("m_SkeletonHasParents"));
    }
}
