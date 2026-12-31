using CDPIUI.Shared.Exceptions.Catalog;
using CDPIUI.Shared.Secrets;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CDPIUI.Core.Security
{
    public enum CatalogCheckResult
    {
        Success,
        FailureNoSignature,
        FailureNotTrustedSignature,
        FailureNotValid,
        FailureUnknown
    }

    public class CertificateCheck
    {
        public static async Task<CatalogCheckResult> CheckCatalog(string catalogFile, string compareDirectory)
        {
            CatalogCheckResult catalogCheckResult;
            bool result = false;
            try
            {
                result = await OpenAndCompareCatalogFile(catalogFile, compareDirectory);
                if (result) catalogCheckResult = CatalogCheckResult.Success;
                else catalogCheckResult = CatalogCheckResult.FailureNotValid;
            }
            catch (Exception ex)
            {
                if (ex is CertificateNotTrusted) catalogCheckResult = CatalogCheckResult.FailureNotTrustedSignature;
                else if (ex is CryptographicException) catalogCheckResult = CatalogCheckResult.FailureNoSignature;
                else catalogCheckResult = CatalogCheckResult.FailureUnknown;
            }

            await Task.CompletedTask;
            return catalogCheckResult;
        }

        private static async Task<bool> OpenAndCompareCatalogFile(string catalogFile, string compareDirectory)
        {
            using X509Certificate catalogFileSign = X509Certificate.CreateFromSignedFile(catalogFile);
            if (!Secret.TrustedCertificates.Contains(catalogFileSign.GetCertHashString()))
            {
                throw new CertificateNotTrusted("Certificate not trusted");
            }
            
            ProcessStartInfo startInfo = new()
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoProfile -NonInteractive -Command \"Test-FileCatalog " +
                    "-CatalogFilePath $env:CDPIUI_CATALOG -Path $env:CDPIUI_PACK -FilesToSkip catalog.cat\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            // Windows PowerShell must load its own Security module even if CDPIUI was started from pwsh.
            startInfo.Environment.Remove("PSModulePath");
            startInfo.Environment["CDPIUI_CATALOG"] = catalogFile;
            startInfo.Environment["CDPIUI_PACK"] = compareDirectory;

            using var process = new Process { StartInfo = startInfo };
            process.Start();
            // Drain both redirected pipes before waiting for Test-FileCatalog to exit.
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                if (!process.HasExited) process.Kill();
                throw;
            }
            await Task.WhenAll(output, errors);

            return process.ExitCode == 0 &&
                string.Equals((await output).Trim(), "Valid", StringComparison.OrdinalIgnoreCase);
        }
    }
}
