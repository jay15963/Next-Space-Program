using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Server.Context;
using Store = Server.System.VesselStoreSystem;

namespace Nsp.Server
{
    // One short redo record under BackupLock. The stock backup rewrites
    // existing vessels, but never removes a boarded EVA's obsolete file.
    internal static class CrewJournal
    {
        private static string PathName => Path.Combine(ServerContext.UniverseDirectory,"NSP-Crew.pending");

        private static string TimesFile => Path.Combine(ServerContext.UniverseDirectory,"NSP-Crew.times");
        private sealed class Record
        {
            public Dictionary<Guid,string> Vessels { get; set; }
            public Dictionary<Guid,double> Times { get; set; }
        }

        internal static Dictionary<Guid,double> LoadTimes()
        {
            if (!File.Exists(TimesFile)) return new();
            using var input = File.OpenRead(TimesFile);
            var times = JsonSerializer.Deserialize<Dictionary<Guid,double>>(input);
            if (times == null) throw new InvalidDataException("Missing crew time data");
            foreach (var item in times)
                if (item.Key == Guid.Empty || !double.IsFinite(item.Value))
                    throw new InvalidDataException("Invalid crew time");
            return times;
        }

        internal static void Save(Dictionary<Guid,string> edits,Dictionary<Guid,double> times)
        {
            Validate(edits);
            var temp = PathName+".tmp";
            using (var stream = new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,new Record { Vessels=edits, Times=times });
                stream.Flush(true);
            }
            // Do not overwrite an unfinished transaction after an I/O failure.
            File.Move(temp,PathName);
        }

        private static void Validate(Dictionary<Guid,string> edits)
        {
            if (edits == null || edits.Count < 1 || edits.Count > 2)
                throw new InvalidDataException("Invalid crew transaction");
            int writes = 0;
            foreach (var entry in edits)
            {
                if (entry.Key == Guid.Empty) throw new InvalidDataException("Invalid vessel ID");
                if (entry.Value == null) continue;
                if (!VesselCheckpoint.Inspect(entry.Key,Encoding.UTF8.GetBytes(entry.Value),out _,out _))
                    throw new InvalidDataException("Invalid crew vessel");
                writes++;
            }
            if (writes == 0) throw new InvalidDataException("Missing crew destination");
        }

        internal static void Finish()
        {
            if (!File.Exists(PathName)) return;
            Record record;
            using (var stream = File.OpenRead(PathName))
            {
                if (stream.Length > 12L*VesselCheckpoint.MaxRecord + 1024)
                    throw new InvalidDataException("Oversized crew transaction");
                record = JsonSerializer.Deserialize<Record>(stream);
            }
            var edits = record?.Vessels;
            Validate(edits);
            if (record.Times == null || record.Times.Count != edits.Count)
                throw new InvalidDataException("Invalid crew timestamps");
            var times = LoadTimes();
            foreach (var id in edits.Keys)
            {
                if (!record.Times.TryGetValue(id,out var t) || !double.IsFinite(t))
                    throw new InvalidDataException("Missing vessel timestamp");
                times[id] = t;
            }
            foreach (var entry in edits)
            {
                var file = Path.Combine(Store.VesselsPath,entry.Key.ToString()+Store.VesselFileFormat);
                if (entry.Value == null) File.Delete(file);
                else
                {
                    File.WriteAllText(file+".crew",entry.Value);
                    File.Move(file+".crew",file,true);
                }
            }
            File.WriteAllText(TimesFile+".tmp",JsonSerializer.Serialize(times));
            File.Move(TimesFile+".tmp",TimesFile,true);
            File.Delete(PathName);
        }
    }
}
