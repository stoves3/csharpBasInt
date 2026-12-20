using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using stoves3.basInt.csharp.conversion;
using stoves3.basInt.csharp.core;
using stoves3.basInt.csharp.UI;
using stoves3.basInt.sourceSample;

namespace stoves3.basInt.csharp.RunApp
{
    internal class Program
    {
        static async Task<int> Main(string[] args)
        {
            if (args.Length > 0 && args[0].Equals("--legacy-sample", StringComparison.OrdinalIgnoreCase))
            {
                new FunctionDefs(new stoves3.basInt.csharp.UI.Console()).Run();
                return 0;
            }

            string basPath = null;
            string exportDir = null;

            for (int i = 0; i < args.Length; i++)
            {
                if ((args[i] == "--export" || args[i] == "-e") && i + 1 < args.Length)
                {
                    exportDir = args[++i];
                }
                else if (args[i] == "--help" || args[i] == "-h")
                {
                    PrintUsage();
                    return 0;
                }
                else
                {
                    basPath = args[i];
                }
            }

            string programName;
            string sourceText;

            if (!string.IsNullOrWhiteSpace(basPath))
            {
                if (!File.Exists(basPath))
                {
                    System.Console.Error.WriteLine($"Error: File not found: {basPath}");
                    return 1;
                }
                programName = Path.GetFileName(basPath);
                sourceText = Cp437.DecodeBasBytes(await File.ReadAllBytesAsync(basPath));
            }
            else
            {
                programName = "CRAZYKNT.BAS";
                sourceText = SamplePrograms.LoadCrazyKnightSource();
            }

            var program = QBasicParser.Parse(sourceText, programName);
            var transpiled = QBasicToCSharpTranspiler.Transpile(program);

            if (!string.IsNullOrWhiteSpace(exportDir))
            {
                ConsoleAppExporter.ExportToDirectory(exportDir, program, transpiled);
                System.Console.WriteLine($"Exported standalone .NET 8 Console App for {programName} to: {Path.GetFullPath(exportDir)}");
                return 0;
            }

            var host = new ConsoleQBasicHost();
            host.FileSystem.WriteTextFile($"C:\\QBASIC\\{programName}", sourceText, "Program");
            var interpreter = new QBasicInterpreter(program, host, transpiled.BasToCSharpLineMap);

            using var cts = new CancellationTokenSource();
            System.Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

            try
            {
                await interpreter.RunAsync(cts.Token);
            }
            finally
            {
                System.Console.ResetColor();
            }
            return 0;
        }

        private static void PrintUsage()
        {
            System.Console.WriteLine("csharpBasInt — .NET QBasic / QuickBasic Interpreter & Transpiler (Console Client)");
            System.Console.WriteLine();
            System.Console.WriteLine("Usage:");
            System.Console.WriteLine("  dotnet run                             Run built-in CRAZYKNT.BAS");
            System.Console.WriteLine("  dotnet run -- <file.bas>               Run any .BAS file");
            System.Console.WriteLine("  dotnet run -- <file.bas> --export DIR  Transpile & export standalone .NET 8 console project");
            System.Console.WriteLine("  dotnet run -- --legacy-sample          Run original hand-converted FunctionDefs sample");
        }
    }
}
