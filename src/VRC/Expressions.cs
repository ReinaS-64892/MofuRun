using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace VRC.SDK3.Avatars.ScriptableObjects
{
    public class VRCExpressionsMenu : ScriptableObject
    {
        public const int MAX_CONTROLS = 8;
        public VRCExpressionParameters Parameters;
        public class Control
        {
            public enum ControlType { Button=101, Toggle=102, SubMenu=103, TwoAxisPuppet=201, FourAxisPuppet=202, RadialPuppet=203 }
            public class Parameter { public string name = ""; }
            public class Label { public string name = ""; public Texture2D icon; }
            public string name = "";
            public Texture2D icon;
            public ControlType type=ControlType.Toggle;
            public enum Style { Style1,Style2,Style3,Style4 }
            public Style style;
            public Parameter parameter = new();
            public float value = 1;
            public VRCExpressionsMenu subMenu;
            public Parameter[] subParameters = [];
            public Label[] labels = [];
        }
        public List<Control> controls = new();
    }
    public class VRCExpressionParameters : ScriptableObject
    {
        public enum ValueType { Int, Float, Bool }
        public class Parameter
        {
            public string name = "";
            public ValueType valueType;
            public float defaultValue;
            public bool saved, networkSynced=true;
            public const int MinBitWidth=2,MaxBitWidth=8;
            public const float MinLerpDuration=0,MaxLerpDuration=300;
            public enum ValueRepresentation { Unsigned,Signed }
            public int bitWidth=8;
            public bool flippedRepresentation,useCustomLerpDuration;
            public float customLerpDuration;
            public float? GetCustomLerpDuration()=>useCustomLerpDuration ? customLerpDuration : null;
            public int GetBitWidthByType()=>valueType==ValueType.Bool?1:bitWidth==0?8:System.Math.Clamp(bitWidth,2,8);
            public ValueRepresentation GetRepresentationByType()=>(valueType==ValueType.Float)^flippedRepresentation ? ValueRepresentation.Signed : ValueRepresentation.Unsigned;
        }
        public const int MAX_PARAMETER_COST = 256;
        public bool isEmpty;
        public Parameter[] parameters = [];
        public Parameter FindParameter(string name) => parameters.FirstOrDefault(p=>p.name==name);
        public static int TypeCost(ValueType type) => type == ValueType.Bool ? 1 : 8;
        public int CalcTotalCost() => parameters.Where(p=>p.networkSynced).Sum(p=>p.GetBitWidthByType());
    }
}

namespace VRC.SDK3.Avatars.Components
{
    public partial class VRCAvatarDescriptor
    {
        public struct ColliderConfig
        {
            public enum State { Automatic, Custom, Disabled }
            public State state;
            public bool isMirrored;
            public Transform transform;
            public Vector3 position;
            public Quaternion rotation;
            public float radius, height;
        }
        public ColliderConfig collider_head, collider_torso, collider_handL, collider_handR,
            collider_fingerIndexL, collider_fingerIndexR, collider_fingerMiddleL, collider_fingerMiddleR,
            collider_fingerRingL, collider_fingerRingR, collider_fingerLittleL, collider_fingerLittleR, collider_footL, collider_footR;
        public bool customExpressions;
        public VRCExpressionsMenu expressionsMenu;
        public VRCExpressionParameters expressionParameters;
    }
}
