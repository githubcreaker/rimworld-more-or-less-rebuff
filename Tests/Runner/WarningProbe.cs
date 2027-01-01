using System;
using System.Collections.Generic;

// The real harness check and shared counter run against these game log entries.
namespace Verse
{
    internal enum LogMessageType { Message, Warning, Error }
    internal sealed record LogMessage(string text, int repeats, LogMessageType type = LogMessageType.Warning);

    internal static class Log
    {
        internal static readonly List<LogMessage> Messages = new();
    }
}

namespace MLRTest
{
    public partial class MLRTestComponent
    {
        private string scenario;

        private static void Check(bool ok, string name, string detail) =>
            Console.WriteLine(ok ? "PASS" : "FAIL " + detail);

        private static void Main(string[] args)
        {
            // Each line represents one retained entry, with the number of times the game logged it.
            var level = Enum.Parse<Verse.LogMessageType>(args[1]);
            while (Console.ReadLine() is string line)
            {
                int space = line.IndexOf(' ');
                Verse.Log.Messages.Add(new Verse.LogMessage(line[(space + 1)..], int.Parse(line[..space]), level));
            }
            new MLRTestComponent { scenario = args[0] }.CheckStartupWarnings();
        }
    }
}
