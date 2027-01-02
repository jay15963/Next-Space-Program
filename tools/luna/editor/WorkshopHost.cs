using System;
using System.Linq;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using Server.Client;
using Server.Context;
using Nsp.Editor;
using W=Nsp.Editor.WorkshopWire;
using Pointer=Nsp.Editor.WorkshopPointer;

namespace Nsp.Time
{
    public sealed partial class ClockPlugin
    {
        private WorkshopStore workshop;
        private long nextPointer;
        private sealed partial class Seat
        {
            internal long Visit, LastEdit, LastPointer;
            internal bool Editing;
            internal byte LastResult;
        }

        private void WorkshopReply(Seat seat,byte op,long seq=0)
        {
            string craft=op==W.Error?"":workshop.Current;
            var update=new W(op,seat.Session,seat.Visit,seq,workshop?.Revision??0,craft);
            Deliver(seat.Connection,W.Channel,update.Encode());
        }

        private void ForwardPointer(Seat from,Pointer p)
        {
            if (workshop==null || !from.Editing || clock.Paused || returning>0 || quick!=null ||
                p==null || p.Author.Length!=0 || p.Session!=from.Session || p.Visit!=from.Visit ||
                p.Revision!=workshop.Revision || p.Seq<=from.LastPointer) return;
            from.LastPointer=p.Seq;
            // No user-supplied label and no exposure of other seats' session IDs.
            p.Author=from.Connection.PlayerName;
            p.Seq=++nextPointer;
            foreach(var peer in seats.Values)
            {
                if(peer==from || !peer.Linked || peer.Leaving || !peer.Editing ||
                    !peer.Connection.Authenticated) continue;
                p.Session=peer.Session;
                p.Visit=peer.Visit;
                var bytes=p.Encode();
                if(bytes!=null) Deliver(peer.Connection,W.Channel,bytes);
            }
        }

        private bool WorkshopMessage(ClientStructure client,IClientMessageBase msg)
        {
            if(!(msg.Data is ModMsgData data) || data.ModName!=W.Channel) return false;
            msg.Handled=true;
            if(!client.Authenticated || msg.VersionMismatch || data.Relay || !data.Reliable) return true;
            lock(gate)
            {
                if(quickClosing || clock==null || !seats.TryGetValue(client,out var s) ||
                    !ReferenceEquals(s.Connection,client) || s.Leaving || !s.Linked) return true;
                if(Pointer.Matches(data.Data,data.NumBytes))
                {
                    ForwardPointer(s,Pointer.Read(data.Data,data.NumBytes));
                    return true;
                }
                var p=W.Read(data.Data,data.NumBytes);
                if(p==null || p.Session!=s.Session || p.Visit<s.Visit) return true;
                try
                {
                    if(p.Op==W.Join)
                    {
                        if(p.Visit==s.Visit && !s.Editing) return true;
                        if(p.Visit!=s.Visit)
                        {
                            s.Visit=p.Visit; s.LastEdit=s.LastPointer=0; s.LastResult=W.State;
                        }
                        s.Editing=true;
                        if(workshop==null) workshop=new WorkshopStore(ServerContext.UniverseDirectory);
                        WorkshopReply(s,W.State);
                        return true;
                    }
                    if(p.Visit!=s.Visit || !s.Editing) return true;
                    if(p.Op==W.Leave) { s.Editing=false; return true; }
                    if(workshop==null) return true;
                    if(p.Op==W.Seen)
                    {
                        if(p.Revision!=workshop.Revision) WorkshopReply(s,W.State);
                        return true;
                    }
                    if(p.Op!=W.Edit || p.Seq<s.LastEdit) return true;
                    if(p.Seq==s.LastEdit) { WorkshopReply(s,s.LastResult,p.Seq); return true; }
                    s.LastEdit=p.Seq; s.LastResult=W.Error;
                    if(clock.Paused || returning>0 || quick!=null)
                    { WorkshopReply(s,W.Error,p.Seq); return true; }
                    long before=workshop.Revision;
                    bool ok=workshop.Commit(p.Revision,p.Craft);
                    s.LastResult=ok?W.State:W.Conflict;
                    WorkshopReply(s,s.LastResult,p.Seq);
                    if(ok && before!=workshop.Revision)
                    {
                        foreach (var peer in seats.Values)
                            if(peer!=s && peer.Editing && peer.Linked && !peer.Leaving && peer.Connection.Authenticated)
                                WorkshopReply(peer,W.State);
                        Log($"workshop revision={workshop.Revision} merged={p.Revision!=before}");
                    }
                }
                catch(Exception e)
                {
                    Log($"workshop failed: {e.GetType().Name}");
                    if(s.Editing) WorkshopReply(s,W.Error,p.Seq);
                }
            }
            return true;
        }
    }
}
