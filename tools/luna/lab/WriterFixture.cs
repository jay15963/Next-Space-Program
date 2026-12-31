using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

// Synthetic analogue of the generated host. No server startup, network or disk access.
public static class WriterFixture
{
    public static readonly object BackupLock = new object();
    private static readonly ConcurrentDictionary<int, string> Memory = new ConcurrentDictionary<int, string>();
    private static string disk, reply;
    private static int caller, checks;

    // Keep these two Task.Run closures. The test passes them through the exact
    // same transformation as the setter and delayed delete in Server.dll.
    public static void Writer(string value)
    {
        if (value == null) return;
        Task.Run(() => {
            Inside();
            if (value == "error") throw new InvalidOperationException("fixture");
            Memory[1] = value;
        });
    }

    public static void Remove(int id)
    {
        Inside();
        Memory.TryRemove(id, out _);
        Task.Run(() => { lock (BackupLock) { Inside(); if (id == 1) disk = null; } });
    }

    public static void Dispatch(int kind, string data)
    {
        Inside();
        switch (kind)
        {
            case 0: return;
            case 1: Writer(data); return;
            case 2: Remove(1); return;
            case 3: reply = Memory[1]; return;
            case 4: Writer(null); return;
            case 5: throw new ArgumentException();
            default: throw new NotSupportedException();
        }
    }

    private static void Assert(bool value, string message)
    {
        if (!value) throw new Exception(message);
        Interlocked.Increment(ref checks);
    }
    private static void Inside()
    {
        Assert(Thread.CurrentThread.ManagedThreadId == caller, "deferred callback");
        Assert(Monitor.IsEntered(BackupLock), "guard missing");
    }
    private static void Backup()
    {
        lock (BackupLock) { disk = Memory[1]; }
    }
    private static void Commit(string expected, string final)
    {
        lock (BackupLock) { Assert(Memory.TryUpdate(1, final, expected), "atomic swap"); }
    }

    public static int Run()
    {
        caller = Thread.CurrentThread.ManagedThreadId;
        Dispatch(0, null);
        Dispatch(4, null);
        Assert(!Monitor.IsEntered(BackupLock), "early returns release");
        for (int i = 0; i < 32; ++i) Dispatch(1, i.ToString());
        Assert(Memory[1] == "31", "last ingress before final");
        try { Dispatch(1, "error"); throw new Exception("missing setter failure"); }
        catch (InvalidOperationException e) { Assert(e.Message == "fixture", "different failure"); }
        Assert(!Monitor.IsEntered(BackupLock), "exception release");

        // Force an older backup to take a snapshot and hold the gate. It must
        // publish before the atomic replacement, never after a newer backup.
        using (var got = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        {
            var stale = new Thread(() => {
                lock (BackupLock)
                {
                    string snapshot = Memory[1];
                    got.Set();
                    if (release.Wait(3000)) disk = snapshot;
                }
            }) { IsBackground = true };
            stale.Start();
            Assert(got.Wait(3000), "snapshot never reached");
            try { Assert(!Monitor.TryEnter(BackupLock), "overlapping backup"); }
            finally { release.Set(); }
            Commit("31", "final");
            Assert(stale.Join(3000) && disk == "31", "backup was not first");
        }
        Dispatch(3, null);
        Backup();
        Assert(reply == "final" && disk == "final", "sync or backup stale");
        Dispatch(2, null);
        Assert(!Memory.ContainsKey(1) && disk == null, "late removal");
        Dispatch(1, "new owner");
        Backup();
        lock (BackupLock)
        {
            Assert(!Memory.TryUpdate(1, "stale", "final"), "old reference admitted");
            Assert(Memory[1] == disk && disk == "new owner", "recreated image skew");
        }
        Assert(!Monitor.IsEntered(BackupLock), "guard leaked");
        return checks;
    }
}
