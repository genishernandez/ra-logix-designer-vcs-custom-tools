using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace L5xGitLib;

public static class AcdMetadataRecorder
{
    private const string LogHeaderPrefix = "Data generació registre (.txt):";

    public static void SaveAcdMetadata(string acdFilePath, string destPath)
    {
        if (string.IsNullOrWhiteSpace(acdFilePath) || string.IsNullOrWhiteSpace(destPath))
            return;

        FileInfo acdInfo = new FileInfo(acdFilePath);

        if (!acdInfo.Exists)
            return;

        // 1. Construir el nom de l'arxiu (mateix nom base + .txt) a l'arrel del repo
        string baseName = Path.GetFileNameWithoutExtension(acdInfo.Name);
        string currentTxtFileName = $"{baseName}.txt";
        string destinationTxtPath = Path.Combine(destPath, currentTxtFileName);

        // 2. Eliminar registres .txt anteriors generats per aquesta eina si el .ACD ha canviat de nom
        RemovePreviousMetadataLogs(destPath, currentTxtFileName);

        // 3. Obtenir dades del sistema, Git i propietaris de l'arxiu
        string usuariWindows = Environment.UserName;
        string usuariDomini = $"{Environment.UserDomainName}\\{Environment.UserName}";
        string usuariGit = GetGitUserName(destPath);
        string nomPc = Environment.MachineName;

        string propietariWindows = GetFileOwner(acdInfo);
        var (autorAcd, modificatPerAcd) = GetAcdInternalAuthors(acdInfo.FullName);

        // 4. Preparar el contingut amb la data de generació del .txt a l'inici de tot
        string[] lines =
        [
            $"{LogHeaderPrefix} {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            $"Nom: {acdInfo.Name}",
            $"Ruta: {acdInfo.FullName}",
            $"Creat: {acdInfo.CreationTime:yyyy-MM-dd HH:mm:ss}",
            $"Autor (Studio 5000): {autorAcd}",
            $"Propietari Windows (NTFS): {propietariWindows}",
            $"Modificat: {acdInfo.LastWriteTime:yyyy-MM-dd HH:mm:ss}",
            $"Últim editor (Studio 5000): {modificatPerAcd}",
            $"Usuari Commit Windows: {usuariWindows}",
            $"Domini\\Usuari Commit: {usuariDomini}",
            $"Usuari Commit Git: {usuariGit}",
            $"PC Commit: {nomPc}"
        ];

        // 5. Escriure a disc en UTF-8 (sobreescriu si ja existeix)
        File.WriteAllLines(destinationTxtPath, lines, Encoding.UTF8);
    }

    private static void RemovePreviousMetadataLogs(string destPath, string currentTxtFileName)
    {
        if (!Directory.Exists(destPath))
            return;

        foreach (string txtPath in Directory.EnumerateFiles(destPath, "*.txt", SearchOption.TopDirectoryOnly))
        {
            string fileName = Path.GetFileName(txtPath);
            if (fileName.Equals(currentTxtFileName, StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                string? firstLine = File.ReadLines(txtPath, Encoding.UTF8).FirstOrDefault();
                if (firstLine != null && firstLine.TrimStart('\uFEFF').StartsWith(LogHeaderPrefix, StringComparison.Ordinal))
                {
                    File.Delete(txtPath);
                }
            }
            catch
            {
                // Ignorem si un fitxer està bloquejat o no es pot llegir
            }
        }
    }

    private static string GetFileOwner(FileInfo fileInfo)
    {
        if (!OperatingSystem.IsWindows())
            return "Només disponible a Windows";

        try
        {
            FileSecurity security = fileInfo.GetAccessControl();
            IdentityReference? owner = security.GetOwner(typeof(NTAccount));
            return owner?.Value ?? "Desconegut";
        }
        catch
        {
            return "No accessible";
        }
    }

    private static (string Author, string LastSavedBy) GetAcdInternalAuthors(string filePath)
    {
        if (!OperatingSystem.IsWindows())
            return ("Només disponible a Windows", "Només disponible a Windows");

        try
        {
            Type? shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType == null) return ("No disponible", "No disponible");

            dynamic? shell = Activator.CreateInstance(shellType);
            if (shell == null) return ("No disponible", "No disponible");

            string? folderPath = Path.GetDirectoryName(filePath);
            string fileName = Path.GetFileName(filePath);
            if (folderPath == null) return ("No disponible", "No disponible");

            dynamic folder = shell.NameSpace(folderPath);
            dynamic item = folder.ParseName(fileName);

            string author = folder.GetDetailsOf(item, 20);
            string lastSavedBy = "";

            for (int i = 0; i < 350; i++)
            {
                string header = folder.GetDetailsOf(null, i);
                if (string.IsNullOrEmpty(header)) continue;

                if (header.Equals("Last saved by", StringComparison.OrdinalIgnoreCase) ||
                    header.Equals("Guardado por última vez por", StringComparison.OrdinalIgnoreCase) ||
                    header.Equals("Desat per última vegada per", StringComparison.OrdinalIgnoreCase))
                {
                    lastSavedBy = folder.GetDetailsOf(item, i);
                    break;
                }
            }

            return (
                string.IsNullOrWhiteSpace(author) ? "No informat al .ACD" : author,
                string.IsNullOrWhiteSpace(lastSavedBy) ? "No informat al .ACD" : lastSavedBy
            );
        }
        catch
        {
            return ("Error llegint metadades", "Error llegint metadades");
        }
    }

    private static string GetGitUserName(string workingDirectory)
    {
        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = "config user.name",
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var process = Process.Start(startInfo);
            if (process == null) return "Desconegut";

            string output = process.StandardOutput.ReadToEnd().Trim();
            if (!process.WaitForExit(3000))
            {
                process.Kill();
                return "Temps esgotat";
            }

            return string.IsNullOrWhiteSpace(output) ? "No configurat" : output;
        }
        catch
        {
            return "Error obtenint usuari Git";
        }
    }
}
