using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;

namespace Nsp.Qa
{
    // One child process with its console saved to a file. Reading happens on the
    // thread pool, a slow script can never block the host on a full pipe.
    public sealed class LabProcess : IDisposable
    {
        private readonly Process process;
        private readonly TextWriter file;
        private readonly ConcurrentQueue<string> lines = new ConcurrentQueue<string>();

        public LabProcess(string program, string[] arguments, string folder, string log)
        {
            // The child shares this console: Luna sets its title on Windows, and
            // closing the window also ends the host instead of orphaning it.
            var start = new ProcessStartInfo(program) {
                WorkingDirectory = folder, UseShellExecute = false,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var item in arguments) start.ArgumentList.Add(item);
            file = TextWriter.Synchronized(new StreamWriter(log) { AutoFlush = true });
            process = new Process { StartInfo = start };
            process.OutputDataReceived += Keep;
            process.ErrorDataReceived += Keep;
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
        }

        private void Keep(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            file.WriteLine(e.Data);
            lines.Enqueue(e.Data);
        }

        public bool Running => !process.HasExited;
        public int ExitCode => process.ExitCode;
        public string Next() => lines.TryDequeue(out var line) ? line : null;

        public void Send(string command)
        {
            process.StandardInput.WriteLine(command);
            process.StandardInput.Flush();
        }

        // Luna 0.29.2 has no quit command. Ask for a backup first when the
        // universe matters. Only this child is ended, never a program by name.
        public void Stop()
        {
            if (!process.HasExited) process.Kill();
            process.WaitForExit();
        }

        public void Dispose() { Stop(); process.Dispose(); file.Dispose(); }
    }
}
