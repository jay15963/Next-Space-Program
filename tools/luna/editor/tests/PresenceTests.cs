using System;
using System.Collections.Generic;
using System.Reflection;
using LmpClient.Nsp;
using UnityEngine;
using Pointer=Nsp.Editor.WorkshopPointer;

// A minimum draw-call recorder. Only translate X. Pixel blending, real camera
// input, shader availability and individual KSP part animations require Unity.
public static class PresenceTests
{
    static int checks;
    static void Check(bool b,string name)
    {
        if(!b) throw new Exception("Failed "+name);
        checks++;
    }
    static void Tick(double now,long revision=1)
    {
        Graphics.Positions.Clear();
        WorkshopPresence.Tick(101,5,revision,now);
    }
    public static void Run()
    {
        foreach(var patch in new[]{typeof(VabKeepOrbit),typeof(VabKeepZoom),typeof(SphKeepOrbit),typeof(SphKeepZoom)})
        {
            var prefix=patch.GetMethod("Prefix",BindingFlags.Static|BindingFlags.NonPublic);
            WorkshopClient.KeepView=false;
            Check((bool)prefix.Invoke(null,null),"normal framing");
            WorkshopClient.KeepView=true;
            Check(!(bool)prefix.Invoke(null,null),"preserve remote framing");
        }
        var ship=EditorLogic.fetch.ship;
        var parent=new Part(10,3);
        var child=new Part(11,4);
        var untouched=new Part(12,8);
        ship.parts.AddRange(new[]{parent,child,untouched});
        parent.children.Add(child);
        EditorLogic.SelectedPart=parent;
        Input.mousePosition=new Vector3(400,150,0);
        Tick(.1);
        var p=FlightChannel.Last;
        Check(p.Roots.Length==1 && p.Roots[0].Id==10 && p.X==.5f && p.Y==.25f,"floating root and viewport");
        EditorLogic.SelectedPart=null;
        Check(WorkshopPresence.DragEnded,"release expedites ship update");
        p.Author="Guest";
        p.Roots[0].X=20;
        WorkshopPresence.Receive(p,.13);
        Tick(.14);
        Check(FlightChannel.Last.Roots.Length==0,"release published");
        Check(parent.Hidden && child.Hidden && !untouched.Hidden,"old subtree hidden only");
        Check(Graphics.Positions.Count==2 && Graphics.Positions[0]==20 && Graphics.Positions[1]==21,
            "subtree offsets preserved");
        Check(parent.transform.position.x==3 && child.transform.position.x==4 && ship.parts.Count==3,
            "no ship mutations");
        WorkshopPresence.Draw();
        Check(GUI.LastLabel.Contains("Guest"),"cursor attribution");
        p.Roots[0].X=30; p.Seq++;
        WorkshopPresence.Receive(p,.2);
        Tick(.22);
        Check(Graphics.Positions[0]>20 && Graphics.Positions[0]<30,"interpolated movement");
        Tick(1.5);
        Check(!parent.Hidden && !child.Hidden && Graphics.Positions.Count==0,"silence timeout");
        WorkshopPresence.Receive(p,1.6);
        Tick(1.61);
        Check(!parent.Hidden,"stale preview rejected");
        p.Seq++;
        WorkshopPresence.Receive(p,1.7);
        Tick(1.71);
        Check(parent.Hidden,"new drag");
        Tick(1.72,2);
        Check(!parent.Hidden,"revision replacement restores renderers");
        p.Revision=2; p.Seq++; p.Roots[0].Id=99;
        PartLoader.Prefab=new Part(99,0);
        WorkshopPresence.Receive(p,1.8);
        Tick(1.81,2);
        Check(!PartLoader.Prefab.Hidden && Graphics.Positions.Count==1,"palette ghost preserves prefab");
        p.Seq++; p.Roots[0].Id=10;
        WorkshopPresence.Receive(p,1.9);
        Tick(1.91,2);
        WorkshopPresence.Clear();
        Check(!parent.Hidden && !child.Hidden,"room exit");
        Console.WriteLine("PASS render-only preview, cursor, camera, cleanup. Checks="+checks);
    }
}

namespace HarmonyLib
{
    class HarmonyPatch:Attribute { public HarmonyPatch(Type t,string name) {} }
    class HarmonyPrefix:Attribute {}
}
class VABCamera {}
class SPHCamera {}
class Ship { public List<Part> parts=new List<Part>(); }
enum ConstructionMode { Place }
class EditorLogic
{
    public static EditorLogic fetch=new EditorLogic();
    public static Part SelectedPart;
    public ConstructionMode EditorConstructionMode;
    public Camera editorCamera=new Camera();
    public Ship ship=new Ship();
}
class Info { public string name="Tank"; public Part partPrefab; }
class Part
{
    public uint craftID;
    public Info partInfo=new Info();
    public Transform transform=new Transform();
    public List<Part> children=new List<Part>(),symmetryCounterparts=new List<Part>();
    readonly MeshRenderer mesh;
    public bool Hidden=>mesh.forceRenderingOff;
    public Part(uint id,float x)
    {
        craftID=id;
        mesh=new MeshRenderer{localToWorldMatrix=new Matrix4x4{x=x}};
        transform.position=new Vector3(x,0,0);
        transform.worldToLocalMatrix=new Matrix4x4{x=-x};
    }
    public List<Renderer> FindModelRenderersCached()=>new List<Renderer>{mesh};
}
static class PartLoader
{
    public static Part Prefab;
    public static Info getPartInfoByName(string name)=>new Info{partPrefab=Prefab};
}
namespace LmpClient.Nsp
{
    static class EditorAdapter { public static bool Ready=>true; }
    static class WorkshopClient { public static bool KeepView; }
    static class FlightChannel
    {
        public static Pointer Last;
        public static void Send(string name,byte[] bytes)=>Last=Pointer.Read(bytes,bytes.Length);
    }
}
namespace UnityEngine.Rendering
{
    enum ShadowCastingMode {Off}
    enum LightProbeUsage {Off}
    enum BlendMode {SrcAlpha,OneMinusSrcAlpha}
}
namespace UnityEngine
{
    class Camera
    {
        public int cullingMask;
        public object ScreenPointToRay(Vector3 v)=>null;
        public Vector3 WorldToScreenPoint(Vector3 v)=>v;
    }
    class Collider {public T GetComponentInParent<T>() where T:class=>null;}
    class Hit {public Collider collider; public Vector3 point;}
    static class Physics
    {
        public static bool Raycast(object ray,out Hit hit,float d,int mask) {hit=null; return false;}
    }
    struct Vector3
    {
        public float x,y,z;
        public Vector3(float a,float b,float c){x=a;y=b;z=c;}
        public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>new Vector3(Mathf.Lerp(a.x,b.x,t),0,0);
        public static bool operator ==(Vector3 a,Vector3 b)=>a.Equals(b);
        public static bool operator !=(Vector3 a,Vector3 b)=>!a.Equals(b);
        public override bool Equals(object o)=>base.Equals(o);
        public override int GetHashCode()=>base.GetHashCode();
    }
    struct Quaternion
    {
        public float x,y,z,w;
        public Quaternion(float a,float b,float c,float d){x=a;y=b;z=c;w=d;}
        public static Quaternion Slerp(Quaternion a,Quaternion b,float t)=>b;
    }
    struct Matrix4x4
    {
        public float x;
        public static Matrix4x4 TRS(Vector3 v,Quaternion q,Vector3 s)=>new Matrix4x4{x=v.x};
        public static Matrix4x4 operator *(Matrix4x4 a,Matrix4x4 b)=>new Matrix4x4{x=a.x+b.x};
    }
    class Transform
    {
        public Vector3 position,lossyScale;
        public Quaternion rotation=new Quaternion(0,0,0,1);
        public Matrix4x4 worldToLocalMatrix;
    }
    static class Mathf
    {
        public static float Clamp01(float a)=>Math.Clamp(a,0,1);
        public static float Clamp(float v,float a,float b)=>Math.Clamp(v,a,b);
        public static float Exp(float a)=>(float)Math.Exp(a);
        public static float Lerp(float a,float b,float t)=>a+(b-a)*t;
    }
    static class Input { public static Vector3 mousePosition; public static bool GetMouseButton(int i)=>false; }
    static class Time {public static float unscaledDeltaTime=>.016f;}
    static class Screen {public const int width=800,height=600;}
    static class Debug {public static void LogWarning(string msg)=>throw new Exception(msg);}
    enum HideFlags {HideAndDontSave}
    class Object { public static void Destroy(object o){} public HideFlags hideFlags; }
    class GameObject {public bool activeInHierarchy=true;public int layer;}
    class Renderer
    {
        public bool enabled=true,forceRenderingOff;
        public GameObject gameObject=new GameObject();
        public Matrix4x4 localToWorldMatrix;
        public T GetComponent<T>() where T:new()=>new T();
    }
    class MeshRenderer:Renderer {}
    class SkinnedMeshRenderer:Renderer { public Mesh sharedMesh; public void BakeMesh(Mesh m){} }
    class Mesh:Object {public int subMeshCount=1;}
    class MeshFilter { public Mesh sharedMesh=new Mesh(); }
    class Shader { public static Shader Find(string name)=>new Shader(); }
    class Material:Object
    {
        public Material(Shader s){}
        public void SetInt(string name,int value){}
        public int renderQueue; public Color color;
    }
    static class Graphics
    {
        public static List<float> Positions=new List<float>();
        public static void DrawMesh(Mesh mesh,Matrix4x4 matrix,params object[] rest)=>Positions.Add(matrix.x);
    }
    struct Color { public Color(float r,float g,float b,float a){} public static Color white; }
    class Rect { public Rect(float x,float y,float w,float h){} }
    class Texture2D { public static object whiteTexture; }
    static class GUI
    {
        public static Color color;
        public static string LastLabel;
        public static void DrawTexture(Rect r,object t){}
        public static void Label(Rect r,string s)=>LastLabel=s;
    }
}
