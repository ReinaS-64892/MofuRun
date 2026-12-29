using System;
using Anatawa12.AvatarOptimizer;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;

internal static class SerializedPropertyTests
{
    sealed class Settings : ScriptableObject
    {
        public VRCPhysBoneBase.PermissionFilter[] filters=[];
        public string untouched;
    }

    internal static void Verify(Action<bool,string> check)
    {
        var original=new Settings
        {
            filters=[new(){allowSelf=true,contentTypes=DynamicsUsageFlags.Everything},new(){allowOthers=true}],
            untouched="source"
        };
        var copy=new Settings{untouched="destination"};
        using var source=new SerializedObject(original);
        using var destination=new SerializedObject(copy);
        var current=source.FindProperty("filters");
        var target=destination.FindProperty("filters");
        target.CopyDataFrom(current);
        check(copy.filters is [{allowSelf:true,contentTypes:DynamicsUsageFlags.Everything},{allowSelf:false,allowOthers:true}] &&
            current.propertyPath=="filters" && target.propertyPath=="filters" &&
            !ReferenceEquals(copy.filters,original.filters) && copy.untouched=="destination","copy structured properties");
        original.filters=[];
        target.CopyDataFrom(current);
        check(copy.filters.Length==0,"copy empty sequence");
    }
}
