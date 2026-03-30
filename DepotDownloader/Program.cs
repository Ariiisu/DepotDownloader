// This file is subject to the terms and conditions defined
// in file 'LICENSE', which is part of this source code package.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using SteamKit2;

namespace DepotDownloader
{
    class Program
    {
        // CS2 App ID
        const uint CS2_APP_ID = 730;

        // CS2 Depot IDs
        const uint CS2_DEPOT_WINDOWS = 2347771;
        const uint CS2_DEPOT_LINUX = 2347773;

        static async Task<int> Main(string[] args)
        {
            PrintVersion();
            Ansi.Init();

            DebugLog.Enabled = false;

            // Parse minimal options
            var debug = HasArg(args, "-debug");
            var manifestOnly = HasArg(args, "-manifest-only");
            var validate = HasArg(args, "-validate");
            var dir = GetArg(args, "-dir");
            var maxDownloads = GetArgInt(args, "-max-downloads", 8);

            if (debug)
            {
                PrintVersion(true);
                DebugLog.Enabled = true;
                DebugLog.AddListener((category, message) =>
                {
                    Console.WriteLine("[{0}] {1}", category, message);
                });
                var httpEventListener = new HttpDiagnosticEventListener();
            }

            // Parse optional filelist
            var fileList = GetArg(args, "-filelist");
            if (fileList != null)
            {
                try
                {
                    ContentDownloader.Config.UsingFileList = true;
                    ContentDownloader.Config.FilesToDownload = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    ContentDownloader.Config.FilesToDownloadRegex = [];

                    var files = await File.ReadAllLinesAsync(fileList);
                    const string RegexPrefix = "regex:";

                    foreach (var fileEntry in files)
                    {
                        if (string.IsNullOrWhiteSpace(fileEntry))
                            continue;

                        if (fileEntry.StartsWith(RegexPrefix))
                        {
                            var rgx = new Regex(fileEntry[RegexPrefix.Length..], RegexOptions.Compiled | RegexOptions.IgnoreCase);
                            ContentDownloader.Config.FilesToDownloadRegex.Add(rgx);
                        }
                        else
                        {
                            ContentDownloader.Config.FilesToDownload.Add(fileEntry.Replace('\\', '/'));
                        }
                    }

                    Console.WriteLine("Using filelist: '{0}'.", fileList);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Warning: Unable to load filelist: {0}", ex);
                }
            }

            ContentDownloader.Config.DownloadManifestOnly = manifestOnly;
            ContentDownloader.Config.VerifyAll = validate;
            ContentDownloader.Config.MaxDownloads = maxDownloads;

            var baseDir = dir ?? ".";

            Console.WriteLine("CS2 GameData Checker - Downloading depots {0} (Windows) and {1} (Linux)",
                CS2_DEPOT_WINDOWS, CS2_DEPOT_LINUX);
            Console.WriteLine();

            if (!ContentDownloader.InitializeSteam3())
            {
                Console.WriteLine("Error: InitializeSteam failed");
                return 1;
            }

            try
            {
                // Download Windows depot to {baseDir}/windows/
                ContentDownloader.Config.InstallDirectory = Path.Combine(baseDir, "windows");
                Console.WriteLine("=== Downloading Windows depot ({0}) to {1} ===", CS2_DEPOT_WINDOWS, ContentDownloader.Config.InstallDirectory);
                await ContentDownloader.DownloadAppAsync(
                    CS2_APP_ID,
                    [(CS2_DEPOT_WINDOWS, ContentDownloader.INVALID_MANIFEST_ID)],
                    ContentDownloader.DEFAULT_BRANCH).ConfigureAwait(false);

                // Download Linux depot to {baseDir}/linux/
                ContentDownloader.Config.InstallDirectory = Path.Combine(baseDir, "linux");
                Console.WriteLine("=== Downloading Linux depot ({0}) to {1} ===", CS2_DEPOT_LINUX, ContentDownloader.Config.InstallDirectory);
                await ContentDownloader.DownloadAppAsync(
                    CS2_APP_ID,
                    [(CS2_DEPOT_LINUX, ContentDownloader.INVALID_MANIFEST_ID)],
                    ContentDownloader.DEFAULT_BRANCH).ConfigureAwait(false);
            }
            catch (Exception ex) when (
                ex is ContentDownloaderException
                || ex is OperationCanceledException)
            {
                Console.WriteLine(ex.Message);
                return 1;
            }
            catch (Exception e)
            {
                Console.WriteLine("Download failed due to an unhandled exception: {0}", e.Message);
                throw;
            }
            finally
            {
                ContentDownloader.ShutdownSteam3();
            }

            return 0;
        }

        static bool HasArg(string[] args, string param)
        {
            return args.Any(a => a.Equals(param, StringComparison.OrdinalIgnoreCase));
        }

        static string GetArg(string[] args, string param)
        {
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (args[i].Equals(param, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }

        static int GetArgInt(string[] args, string param, int defaultValue)
        {
            var val = GetArg(args, param);
            return val != null && int.TryParse(val, out var result) ? result : defaultValue;
        }

        static void PrintVersion(bool printExtra = false)
        {
            var version = typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
            Console.WriteLine($"CS2 DepotDownloader v{version}");

            if (!printExtra)
            {
                return;
            }

            Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription} on {RuntimeInformation.OSDescription}");
        }
    }
}
