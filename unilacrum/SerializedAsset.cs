// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Text;
using Unilacrum.Yaml.Wire;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Unilacrum.AssetBundle;

// Read self-describing asset data, using the same version 22 layout as
// PrefabBundleWriter.SerializedFile. Only selected asset classes are decoded.
// Format references https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/SerializedFile.cs
// https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/TypeTreeHelper.cs
internal sealed class SerializedAsset
{
    internal ComponentValue Fields {get;}
    internal ReadOnlyMemory<byte> ShapeVertices {get;private set;}
    internal byte[]? Indices {get;private set;}
    internal byte[]? ImageData {get;private set;}
    internal byte[]? VertexBuffer {get;private set;}

    // Embedded type trees describe the wire layout. They do not select
    // assemblies, CLR types or executable converters.
    sealed class Field(string type,string name,int width,int flags)
    {
        internal readonly string Type=type,Name=name;
        internal readonly int Width=width;
        internal readonly bool Aligned=(flags&TypeTree.Align)!=0;
        internal readonly List<Field> Children=new();
    }
    static readonly UTF8Encoding Utf8=new(false,true);
    static InvalidDataException Error(string message)=>new("Serialized asset: "+message);
    static void Check(bool valid,string message)
    {
        if(!valid)throw Error(message);
    }
    internal static SerializedAsset Read(Stream stream,long fileId,int classId)
    {
        string expected=classId switch
        {
            28=>"Texture2D",43=>"Mesh",90=>"Avatar",
            _=>throw new NotSupportedException("Serialized asset class "+classId)
        };
        Span<byte> header=stackalloc byte[48];
        stream.Position=0;
        stream.ReadExactly(header);
        if(ReadInt32BigEndian(header[8..])!=22||header[16]!=0)
            throw new NotSupportedException("Expected a little-endian SerializedFile v22 with a type tree");
        int metadataSize=ReadInt32BigEndian(header[20..]);
        long length=ReadInt64BigEndian(header[24..]),start=ReadInt64BigEndian(header[32..]);
        Check(length==stream.Length&&start>=header.Length&&start<=length&&
            metadataSize>0&&metadataSize<=start-header.Length,"invalid metadata or data range");
        long limit=header.Length+(long)metadataSize;
        void Skip(long count)
        {
            Check(count>=0 && count<=limit-stream.Position,"invalid metadata section");
            stream.Position+=count;
        }
        using var reader=new BinaryReader(stream,Utf8,true);
        for(int i=0;reader.ReadByte()!=0;i++)Check(i<255,"invalid version string");
        Skip(4); // Target platform
        if(!reader.ReadBoolean())throw new NotSupportedException("Serialized asset has no embedded type tree");
        int types=reader.ReadInt32();
        Check(types>=0&&types<=(limit-stream.Position)/35,"invalid type count");
        var layouts=new Dictionary<int,(long Location,int Count,int Strings)>();
        for(int i=0;i<types;i++)
        {
            int id=reader.ReadInt32();
            Skip(3+16+(id==114?16:0)); // Stripped flag, script index, script ID and type identifier
            int nodes=reader.ReadInt32(),strings=reader.ReadInt32();
            Check(nodes>=0&&strings>=0,"negative type tree size");
            if(id==classId)layouts.Add(i,(stream.Position,nodes,strings));
            Skip(nodes*32L+strings);
            Skip(reader.ReadInt32()*4L);
        }
        int records=reader.ReadInt32();
        Check(records>=0 && records<=(limit-stream.Position)/24,"invalid record count");
        long location=-1;
        int size=0,type=-1;
        for(int i=0;i<records;i++)
        {
            Skip((-stream.Position)&3);
            long id=reader.ReadInt64(),offset=reader.ReadInt64();
            int bytes=reader.ReadInt32(),index=reader.ReadInt32();
            if(id!=fileId)continue;
            Check(location<0,"duplicate file ID");
            Check(offset>=0 && bytes>0 && offset<=length-start-bytes,"invalid object range");
            location=start+offset;
            type=index;
            size=bytes;
        }
        Check(stream.Position<=limit,"truncated metadata");
        if(location<0||!layouts.TryGetValue(type,out var layout))throw Error($"missing class {classId} subasset {fileId}");
        stream.Position=layout.Location;
        var root=ReadTree(reader,layout.Count,layout.Strings);
        Check(root.Type==expected,"wrong object type");
        stream.Position=location;
        return new SerializedAsset(root,reader.ReadBytes(size));
    }

    static Field ReadTree(BinaryReader reader,int count,int stringLength)
    {
        Check(count is >0 and <=65536 && stringLength<=16*1024*1024,"unsupported type tree size");
        var rows=reader.ReadBytes(count*32);
        var strings=reader.ReadBytes(stringLength);
        string Label(int offset)
        {
            if(offset<0)return TypeTree.CommonLabel(offset&int.MaxValue);
            Check(offset<strings.Length,"invalid type label");
            int end=Array.IndexOf(strings,(byte)0,offset,Math.Min(4096,strings.Length-offset));
            Check(end>=0,"unterminated type label");
            return Utf8.GetString(strings,offset,end-offset);
        }
        var stack=new List<Field>();
        for(int i=0;i<count;i++)
        {
            var row=rows.AsSpan(i*32,32);
            int depth=row[2];
            Check((depth==0)==(i==0)&&depth<=stack.Count&&depth<=64,"invalid node depth");
            var field=new Field(Label(ReadInt32LittleEndian(row[4..])),Label(ReadInt32LittleEndian(row[8..])),
                ReadInt32LittleEndian(row[12..]),ReadInt32LittleEndian(row[20..]));
            if(depth>0)stack[depth-1].Children.Add(field);
            stack.RemoveRange(depth,stack.Count-depth);
            stack.Add(field);
        }
        return stack[0];
    }

    readonly Document document=new();
    readonly byte[] bytes;
    int position;
    SerializedAsset(Field root,byte[] bytes)
    {
        this.bytes=bytes;
        Value(root);
        Check(position==bytes.Length,"object length does not match its type tree");
        Fields=ComponentValue.FromDocument(document);
    }
    ReadOnlySpan<byte> Take(int length)
    {
        Check(length>=0&&length<=bytes.Length-position,"truncated property");
        var data=bytes.AsSpan(position,length);
        position+=length;
        return data;
    }
    int Count()
    {
        int length=ReadInt32LittleEndian(Take(4));
        Check(length>=0&&length<=bytes.Length-position,"invalid array length");
        return length;
    }
    void Align()=>Take((-position)&3);
    void Text(string value)=>document.Nodes.Add(new Node{Scalar=value});
    void Value(Field field)
    {
        if(field.Type=="string")
        {
            Text(Utf8.GetString(Take(Count())));
            Align();
        }
        else if(field.Type=="TypelessData")
        {
            var data=Take(Count());
            if(field.Name=="image data")
            {
                ImageData=data.ToArray();
                Text("");
            }
            else if(field.Name=="m_DataSize")
            {
                VertexBuffer=data.ToArray();
                Text("");
            }
            else Text(Convert.ToHexString(data));
        }
        else if(field.Children is [{Type:"Array"} array])
        {
            ArrayValue(field,array);
            if(array.Aligned)Align();
        }
        else if(field.Children.Count>0)
        {
            document.Nodes.Add(new Node{Mapping=(uint)field.Children.Count});
            foreach(var child in field.Children)
            {
                Text(child.Name);
                Value(child);
            }
        }
        else Text(Scalar(field));
        if(field.Aligned)Align();
    }
    void ArrayValue(Field field,Field array)
    {
        if(array.Children is not [{Width:4},var item])throw Error("invalid array layout");
        int count=Count();
        if(item.Width>0)Check((long)count*item.Width<=bytes.Length-position,"truncated array");
        if(item.Type is "UInt8" or "char" && item.Width==1&&!item.Aligned)
        {
            var data=Take(count);
            if(field.Name=="m_IndexBuffer")
            {
                Indices=data.ToArray();
                Text("");
            }
            else Text(Convert.ToHexString(data));
        }
        else if(field.Name=="vertices" && item is {Type:"BlendShapeVertex",Width:40} &&
            item.Children is [{Name:"vertex",Width:12},{Name:"normal",Width:12},{Name:"tangent",Width:12},{Name:"index",Width:4}])
        {
            // Avoid constructing millions of short-lived text nodes for
            // the dense delta buffer. Consumers can read the selected rows.
            int length=checked(count*40);
            ShapeVertices=bytes.AsMemory(position,length);
            Take(length);
            document.Nodes.Add(new Node{Sequence=0});
        }
        else
        {
            if(field.Name=="m_Data"&&item.Type is "UInt32" or "unsigned int" && item.Width==4&&!item.Aligned)
            {
                Text(Convert.ToHexString(Take(checked(count*4))));
                return;
            }
            document.Nodes.Add(new Node{Sequence=(uint)count});
            for(int i=0;i<count;i++)
            {
                int start=position;
                Value(item);
                Check(position>start,"empty array item");
            }
        }
    }
    string Scalar(Field item)
    {
        ReadOnlySpan<byte> data=Take(item.Width);
        IFormattable number=(item.Type,item.Width) switch
        {
            ("bool" or "UInt8" or "char",1)=>data[0],
            ("SInt8",1)=>(sbyte)data[0],
            ("short" or "SInt16",2)=>ReadInt16LittleEndian(data),
            ("unsigned short" or "UInt16",2)=>ReadUInt16LittleEndian(data),
            ("int" or "SInt32",4)=>ReadInt32LittleEndian(data),
            ("unsigned int" or "UInt32",4)=>ReadUInt32LittleEndian(data),
            ("SInt64" or "long long",8)=>ReadInt64LittleEndian(data),
            ("unsigned long long" or "UInt64" or "FileSize",8)=>ReadUInt64LittleEndian(data),
            ("float",4)=>ReadSingleLittleEndian(data),
            ("double",8)=>ReadDoubleLittleEndian(data),
            _=>throw Error($"unsupported {item.Type} ({item.Name}, {item.Width} bytes)")
        };
        return number.ToString(null,CultureInfo.InvariantCulture);
    }
}

internal sealed partial class TypeTree
{
    // The writer uses a subset of the public common string table.
    // https://github.com/Perfare/AssetStudio/blob/master/AssetStudio/CommonString.cs
    static readonly Lazy<Dictionary<int,string>> Labels=new(()=>CommonOffsets!.ToDictionary(p=>p.Value,p=>p.Key));
    internal static string CommonLabel(int id)=>id switch
    {
        231=>"long long",807=>"SInt32",914=>"UInt32",947=>"unsigned long long",966=>"unsigned short",
        _=>Labels.Value.GetValueOrDefault(id,"#"+id)
    };
}
