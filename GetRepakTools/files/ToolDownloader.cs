using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

// Downloads retoc and the Rivals build of retoc into a Tools folder next to this exe
static class ToolDownloader {
    static int Main() {
        ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
        int code = 0;
        try {
            Get("https://github.com/trumank/retoc/releases/download/v0.1.5/retoc_cli-x86_64-pc-windows-msvc.zip",
                "cc036b06ad3bdcf7003690b00d82719980c374e48a95bf0654f9959148d263aa", "retoc-0.1.5");
            Get("https://github.com/natimerry/repak-rivals/releases/download/v4.3.0/retoc-rivals-cli-x86_64-pc-windows-msvc.zip",
                "5a476647948c238c7eeaa20f319fd07c03a81263987f67f33de2b508dc5dbc36", "retoc-rivals-4.3.0");
            Console.WriteLine("Done. Both tools are in the Tools folder.");
        } catch (Exception ex) {
            Console.WriteLine("Failed: " + ex.Message);
            code = 1;
        }
        Console.WriteLine("Press Enter to close.");
        Console.ReadLine();
        return code;
    }

    static void Get(string url, string sha, string folder) {
        Console.WriteLine("Downloading " + folder + "...");
        var zip = Path.GetTempFileName();
        try {
            using (var web = new WebClient()) web.DownloadFile(url, zip);
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(zip))
                if (BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLower() != sha)
                    throw new Exception("The " + folder + " download did not match its checksum, so it was not used.");
            var dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Tools", folder);
            Directory.CreateDirectory(dir);
            using (var archive = ZipFile.OpenRead(zip))
                foreach (var entry in archive.Entries)
                    if (entry.Name != "") entry.ExtractToFile(Path.Combine(dir, entry.Name), true);
        } finally { File.Delete(zip); }
    }
}
