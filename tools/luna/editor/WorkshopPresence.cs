using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Pointer = global::Nsp.Editor.WorkshopPointer;
using W = global::Nsp.Editor.WorkshopWire;

namespace LmpClient.Nsp
{
    // Loading a remote revision invokes both KSP events. Skip only the four
    // camera callbacks on a subsequent remote update. Initial framing, local
    // loads, resets, manual camera motion and individual editing are native.
    [HarmonyPatch(typeof(VABCamera), "OnEditorRestart")]
    internal static class VabKeepOrbit
    {
        [HarmonyPrefix] private static bool Prefix() => !WorkshopClient.KeepView;
    }
    [HarmonyPatch(typeof(VABCamera), "OnEditorShipLoad")]
    internal static class VabKeepZoom
    {
        [HarmonyPrefix] private static bool Prefix() => !WorkshopClient.KeepView;
    }
    [HarmonyPatch(typeof(SPHCamera), "OnEditorRestart")]
    internal static class SphKeepOrbit
    {
        [HarmonyPrefix] private static bool Prefix() => !WorkshopClient.KeepView;
    }
    [HarmonyPatch(typeof(SPHCamera), "OnEditorShipLoad")]
    internal static class SphKeepZoom
    {
        [HarmonyPrefix] private static bool Prefix() => !WorkshopClient.KeepView;
    }

    // Render-only replicas. Never instantiate a Part, change its transform,
    // colliders or craft graph, or include an in-flight drag in the checkpoint.
    internal static class WorkshopPresence
    {
        private const double Timeout=1.1;
        private static readonly Dictionary<string,Peer> peers=new Dictionary<string,Peer>();
        private static readonly HashSet<Renderer> hidden=new HashSet<Renderer>();
        private static readonly HashSet<Part> drawn=new HashSet<Part>();
        private static readonly Stack<Part> work=new Stack<Part>();
        private static readonly Dictionary<SkinnedMeshRenderer,Mesh> skins=new Dictionary<SkinnedMeshRenderer,Mesh>();
        private static Material material;
        private static long sequence;
        private static double next, keepalive;
        private static Vector3 lastMouse;
        private static bool dragging, warned;
        private static Part Held => EditorAdapter.Ready &&
            (EditorLogic.fetch.EditorConstructionMode==ConstructionMode.Place || Input.GetMouseButton(0))
            ? EditorLogic.SelectedPart : null;
        internal static bool DragEnded => dragging && Held==null;

        private sealed class Peer
        {
            internal Pointer Packet;
            internal double Seen;
            internal float X,Y;
            internal readonly Vector3[] Position=new Vector3[Pointer.MaxRoots];
            internal readonly Quaternion[] Rotation=new Quaternion[Pointer.MaxRoots];
            internal long Last;
        }

        internal static void Receive(Pointer p,double now)
        {
            if (!peers.TryGetValue(p.Author,out var peer))
                peers.Add(p.Author,peer=new Peer());
            if (p.Seq<=peer.Last) return;
            var previous=peer.Packet;
            if(previous==null || now-peer.Seen>Timeout)
            {
                peer.X=p.X; peer.Y=p.Y;
            }
            for(int i=0;i<p.Roots.Length;i++)
            {
                var root=p.Roots[i];
                if(previous!=null && i<previous.Roots.Length && previous.Roots[i].Id==root.Id &&
                    previous.Roots[i].Part==root.Part && now-peer.Seen<Timeout) continue;
                peer.Position[i]=new Vector3(root.X,root.Y,root.Z);
                peer.Rotation[i]=new Quaternion(root.Qx,root.Qy,root.Qz,root.Qw);
            }
            peer.Last=p.Seq;
            peer.Packet=p;
            peer.Seen=now;
        }

        private static Pointer.Pose Pose(Part part)
        {
            var pos=part.transform.position;
            var rot=part.transform.rotation;
            return new Pointer.Pose{Id=part.craftID,Part=part.partInfo.name,
                X=pos.x,Y=pos.y,Z=pos.z,Qx=rot.x,Qy=rot.y,Qz=rot.z,Qw=rot.w};
        }

        private static void Publish(long session,long visit,long revision,double now,Camera camera)
        {
            var picked=Held;
            if (now<next && (picked!=null)==dragging) return;
            var mouse=Input.mousePosition;
            if (picked==null && !dragging && mouse==lastMouse && now<keepalive) return;
            lastMouse=mouse;
            dragging=picked!=null;
            next=now+.065;
            keepalive=now+.32;
            var p=new Pointer{Session=session,Visit=visit,Seq=++sequence,Revision=revision,
                X=Mathf.Clamp01(mouse.x/Math.Max(1,Screen.width)),Y=Mathf.Clamp01(mouse.y/Math.Max(1,Screen.height))};
            if (picked!=null && picked.partInfo!=null)
            {
                var roots=new List<Pointer.Pose>(Pointer.MaxRoots){Pose(picked)};
                if (picked.symmetryCounterparts!=null)
                    foreach(var twin in picked.symmetryCounterparts)
                    {
                        if(roots.Count>=Pointer.MaxRoots) break;
                        if(twin!=null && twin!=picked && twin.partInfo!=null)
                            roots.Add(Pose(twin));
                    }
                p.Roots=roots.ToArray();
            }
            // Use a real surface point when hovering over a ship. Screen
            // coordinates are the fallback for toolbars and empty space.
            if (Physics.Raycast(camera.ScreenPointToRay(mouse),out var hit,500f,camera.cullingMask) &&
                hit.collider!=null && hit.collider.GetComponentInParent<Part>()!=null)
            {
                p.Anchored=true;
                p.HitX=hit.point.x; p.HitY=hit.point.y; p.HitZ=hit.point.z;
            }
            var bytes=p.Encode();
            if(bytes!=null) FlightChannel.Send(W.Channel,bytes);
        }

        private static void Reveal()
        {
            foreach(var renderer in hidden)
                if(renderer!=null) renderer.forceRenderingOff=false;
            hidden.Clear();
            drawn.Clear();
            work.Clear();
        }

        private static void ClearSkins()
        {
            foreach(var mesh in skins.Values)
                if(mesh!=null) UnityEngine.Object.Destroy(mesh);
            skins.Clear();
        }

        internal static void Release()
        {
            Reveal();
            ClearSkins();
            foreach(var peer in peers.Values) peer.Packet=null;
            dragging=false;
            next=keepalive=0;
        }

        internal static void Clear()
        {
            Release();
            peers.Clear();
            if(material!=null) UnityEngine.Object.Destroy(material);
            material=null;
            sequence=0;
            warned=false;
        }

        private static bool PrepareMaterial()
        {
            if(material!=null) return true;
            var shader=Shader.Find("Legacy Shaders/Transparent/Diffuse") ??
                Shader.Find("Sprites/Default") ?? Shader.Find("KSP/Alpha/Translucent") ??
                Shader.Find("Hidden/Internal-Colored");
            if(shader==null) return false;
            material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            material.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            material.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite",0);
            material.renderQueue=3000;
            material.color=new Color(.17f,.87f,1,.42f);
            return true;
        }

        private static Mesh Geometry(Renderer renderer)
        {
            if (renderer is MeshRenderer)
            {
                var filter=renderer.GetComponent<MeshFilter>();
                return filter==null ? null : filter.sharedMesh;
            }
            if(renderer is SkinnedMeshRenderer skin && skin.sharedMesh!=null)
            {
                if(!skins.TryGetValue(skin,out var baked))
                {
                    baked=new Mesh{hideFlags=HideFlags.HideAndDontSave};
                    skins.Add(skin,baked);
                    skin.BakeMesh(baked);
                }
                return baked;
            }
            return null;
        }

        private static void DrawRoot(Camera camera,Pointer.Pose pose,Vector3 position,Quaternion rotation)
        {
            Part root=null;
            foreach(var part in EditorLogic.fetch.ship.parts)
                if(part!=null && part.craftID==pose.Id && part.partInfo?.name==pose.Part)
                { root=part; break; }
            bool existing=root!=null;
            // When the sender took a new part from the palette, show a mesh
            // from its prefab. Its renderers must never be modified.
            if(!existing) root=PartLoader.getPartInfoByName(pose.Part)?.partPrefab;
            if(root==null || !PrepareMaterial()) return;
            var basis=root.transform;
            var offset=Matrix4x4.TRS(position,rotation,basis.lossyScale)*basis.worldToLocalMatrix;
            work.Push(root);
            while(work.Count>0)
            {
                var part=work.Pop();
                if(part==null || (existing && !drawn.Add(part))) continue;
                if(existing && part.children!=null)
                    foreach(var child in part.children) work.Push(child);
                foreach(var renderer in part.FindModelRenderersCached())
                {
                    if(renderer==null || !renderer.enabled || renderer.forceRenderingOff ||
                        (existing && !renderer.gameObject.activeInHierarchy)) continue;
                    var mesh=Geometry(renderer);
                    if(mesh==null || mesh.subMeshCount==0) continue;
                    var matrix=offset*renderer.localToWorldMatrix;
                    for(int sub=0;sub<mesh.subMeshCount;sub++)
                        Graphics.DrawMesh(mesh,matrix,material,renderer.gameObject.layer,camera,sub,null,
                            ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
                    if(existing)
                    {
                        hidden.Add(renderer);
                        renderer.forceRenderingOff=true;
                    }
                }
            }
        }

        internal static void Tick(long session,long visit,long revision,double now)
        {
            try
            {
                Reveal();
                if(!EditorAdapter.Ready) { Release(); return; }
                var camera=EditorLogic.fetch.editorCamera;
                if(camera==null) return;
                Publish(session,visit,revision,now,camera);
                float blend=1-Mathf.Exp(-28f*Time.unscaledDeltaTime);
                bool preview=false;
                foreach(var peer in peers.Values)
                {
                    var p=peer.Packet;
                    if(p==null) continue;
                    if(now-peer.Seen>Timeout || p.Revision!=revision) { peer.Packet=null; continue; }
                    peer.X=Mathf.Lerp(peer.X,p.X,blend);
                    peer.Y=Mathf.Lerp(peer.Y,p.Y,blend);
                    for(int i=0;i<p.Roots.Length;i++)
                    {
                        var root=p.Roots[i];
                        if(Held!=null && root.Id==Held.craftID) continue;
                        var pos=new Vector3(root.X,root.Y,root.Z);
                        var rot=new Quaternion(root.Qx,root.Qy,root.Qz,root.Qw);
                        peer.Position[i]=Vector3.Lerp(peer.Position[i],pos,blend);
                        peer.Rotation[i]=Quaternion.Slerp(peer.Rotation[i],rot,blend);
                        DrawRoot(camera,root,peer.Position[i],peer.Rotation[i]);
                        preview=true;
                    }
                }
                if(!preview && skins.Count>0) ClearSkins();
            }
            catch(Exception ex)
            {
                Release();
                if(!warned) Debug.LogWarning("[NSP] Workshop preview skipped ("+ex.GetType().Name+")");
                warned=true;
            }
        }

        internal static void Draw()
        {
            if(!EditorAdapter.Ready) return;
            var camera=EditorLogic.fetch.editorCamera;
            if(camera==null) return;
            var saved=GUI.color;
            try
            {
                foreach(var peer in peers.Values)
                {
                    var p=peer.Packet;
                    if(p==null) continue;
                    float x=peer.X*Screen.width, y=(1-peer.Y)*Screen.height;
                    if(p.Anchored || p.Roots.Length>0)
                    {
                        var world=p.Roots.Length>0 ? peer.Position[0] : new Vector3(p.HitX,p.HitY,p.HitZ);
                        var projected=camera.WorldToScreenPoint(world);
                        if(projected.z>0 && projected.x>=0 && projected.x<=Screen.width &&
                            projected.y>=0 && projected.y<=Screen.height)
                        { x=projected.x; y=Screen.height-projected.y; }
                    }
                    GUI.color=new Color(.22f,.91f,1f,.95f);
                    GUI.DrawTexture(new Rect(x-7,y-1,15,3),Texture2D.whiteTexture);
                    GUI.DrawTexture(new Rect(x-1,y-7,3,15),Texture2D.whiteTexture);
                    float left=Mathf.Clamp(x+10,0,Screen.width-145);
                    float top=Mathf.Clamp(y+7,0,Screen.height-27);
                    GUI.color=new Color(.03f,.14f,.22f,.9f);
                    GUI.DrawTexture(new Rect(left,top,144,26),Texture2D.whiteTexture);
                    GUI.color=Color.white;
                    GUI.Label(new Rect(left+6,top+1,135,24),p.Author+(p.Roots.Length==0 ? "" : "  •  movendo"));
                }
            }
            finally { GUI.color=saved; }
        }
    }
}
