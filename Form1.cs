using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Text.Json;

namespace syncing_app
{
    public partial class Form1 : Form
    {
        private string sourcePath;
        private string destPath;
        private string stateFilePath = "sync_state.json";
        private bool isTwoWay = true;
        private System.Threading.Timer syncTimer;

        public Form1()
        {
            InitializeComponent();
        }

        // The Start Button Click Event
        private void btnStart_Click(object sender, EventArgs e)
        {
            sourcePath = txtSource.Text;
            destPath = txtDest.Text;
            isTwoWay = rbTwoWay.Checked;

            // 1. Check if paths are empty BEFORE doing anything else
            if (string.IsNullOrEmpty(sourcePath) || string.IsNullOrEmpty(destPath))
            {
                WriteLog("ERROR: Please enter both Source and Destination paths.");
                return;
            }

            WriteLog("WAIT PLS!");

            WriteLog("Scheduler started. Sync runs every 1 minute.");

            if (rbOneWay.Checked)
            {
                isTwoWay = false;
                WriteLog("Mode: One-Way Sync");
            }
            else
            {
                isTwoWay = true;
                WriteLog("Mode: Two-Way Sync");
            }

            // 2. Run once immediately (FOR TESTING - so you see it work right away)
            RunSync();

            // 3. Start the timer (only once!)
            if (syncTimer == null)
            {
                syncTimer = new System.Threading.Timer(_ => RunSync(), null, 60000, 60000);
            }
        }

        private void RunSync()
        {
            try
            {
                WriteLog("--- Sync Started ---");
                var previousState = LoadState();
                var sourceFiles = ScanDirectory(sourcePath);
                var destFiles = ScanDirectory(destPath);

                // 1. Sync Source to Dest
                foreach (var srcFile in sourceFiles)
                {
                    if (destFiles.ContainsKey(srcFile.Key))
                    {
                        var destFile = destFiles[srcFile.Key];
                        bool sourceChanged = HasChanged(srcFile.Value, previousState, srcFile.Key);
                        bool destChanged = HasChanged(destFile, previousState, srcFile.Key);

                        if (sourceChanged && destChanged && srcFile.Value.Hash != destFile.Hash)
                        {
                            HandleConflict(srcFile.Key, srcFile.Value, destFile);
                        }
                        else if (sourceChanged)
                        {
                            CopyFile(srcFile.Key, sourcePath, destPath);
                        }
                        else if (destChanged && isTwoWay) // ONLY sync back if Two-Way is checked
                        {
                            CopyFile(srcFile.Key, destPath, sourcePath);
                        }
                    }
                    else
                    {
                        // New file in Source -> Always copy to Dest
                        CopyFile(srcFile.Key, sourcePath, destPath);
                    }
                }

                // 2. Sync Dest to Source (ONLY if Two-Way is checked)
                if (isTwoWay)
                {
                    foreach (var destFile in destFiles)
                    {
                        if (!sourceFiles.ContainsKey(destFile.Key))
                        {
                            CopyFile(destFile.Key, destPath, sourcePath);
                        }
                    }
                }

                SaveState(sourceFiles);
                WriteLog("--- Sync Completed Successfully ---");
            }
            catch (Exception ex)
            {
                WriteLog($"ERROR: {ex.Message}");
            }
        }

        private void HandleConflict(string fileName, FileMetadata sourceMeta, FileMetadata destMeta)
        {
            WriteLog($"CONFLICT detected for: {fileName}");
            if (sourceMeta.LastModified > destMeta.LastModified)
                CopyFile(fileName, sourcePath, destPath);
            else
                CopyFile(fileName, destPath, sourcePath);
        }

        private Dictionary<string, FileMetadata> LoadState()
        {
            if (!File.Exists(stateFilePath))
                return new Dictionary<string, FileMetadata>();
            string json = File.ReadAllText(stateFilePath);
            return JsonSerializer.Deserialize<Dictionary<string, FileMetadata>>(json);
        }

        private void SaveState(Dictionary<string, FileMetadata> sourceFiles)
        {
            string json = JsonSerializer.Serialize(sourceFiles, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(stateFilePath, json);
        }

        private bool HasChanged(FileMetadata currentFile, Dictionary<string, FileMetadata> previousState, string relativePath)
        {
            if (!previousState.ContainsKey(relativePath)) return true;
            return previousState[relativePath].Hash != currentFile.Hash;
        }

        private void CopyFile(string relativePath, string sourceRoot, string destRoot)
        {
            string sourceFile = Path.Combine(sourceRoot, relativePath);
            string destFile = Path.Combine(destRoot, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(destFile));
            File.Copy(sourceFile, destFile, true);
            WriteLog($"Copied: {relativePath}");
        }

        private string GetFileHash(string filePath)
        {
            using (var md5 = MD5.Create())
            using (var stream = File.OpenRead(filePath))
            {
                return BitConverter.ToString(md5.ComputeHash(stream)).Replace("-", "").ToLower();
            }
        }

        private Dictionary<string, FileMetadata> ScanDirectory(string path)
        {
            var dict = new Dictionary<string, FileMetadata>();
            if (!Directory.Exists(path)) return dict;

            foreach (var file in Directory.GetFiles(path, "*.*", SearchOption.AllDirectories))
            {
                var info = new FileInfo(file);
                var relativePath = file.Substring(path.Length).TrimStart('\\');
                dict[relativePath] = new FileMetadata
                {
                    LastModified = info.LastWriteTimeUtc,
                    Size = info.Length,
                    Hash = GetFileHash(file)
                };
            }
            return dict;
        }

        private void WriteLog(string message)
        {
            if (log.InvokeRequired)
            {
                log.Invoke(new Action(() => log.Items.Add($"{DateTime.Now:HH:mm:ss} - {message}")));
            }
            else
            {
                log.Items.Add($"{DateTime.Now:HH:mm:ss} - {message}");
            }
        }
    }
}