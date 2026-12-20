using System.Diagnostics;
using System.Text;
using CentralPay.Application.Documents;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace CentralPay.Infrastructure.Services;

public sealed class ExtractionOptions
{
    public const string Section = "Extraction";

    /// <summary>Máximo de páginas lidas por documento (ERS 12.2: inicialmente 20).</summary>
    public int MaxPages { get; set; } = 20;

    /// <summary>Tempo máximo de leitura por documento, incluindo OCR.</summary>
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>Abaixo deste total de caracteres, o PDF é tratado como digitalizado (sem camada de texto).</summary>
    public int MinTextCharacters { get; set; } = 20;

    public OcrOptions Ocr { get; set; } = new();
}

public sealed class OcrOptions
{
    /// <summary>OCR é opcional: exige tesseract (com o idioma) e, para PDF, pdftoppm (poppler-utils) instalados.</summary>
    public bool Enabled { get; set; }

    public string TesseractPath { get; set; } = "tesseract";

    public string PdftoppmPath { get; set; } = "pdftoppm";

    public string Languages { get; set; } = "por";

    /// <summary>Resolução de rasterização das páginas de PDF digitalizado.</summary>
    public int Dpi { get; set; } = 200;
}

/// <summary>
/// Lê o texto de PDFs com PdfPig e, como último recurso, faz OCR com tesseract em processo separado
/// (sem shell, diretório temporário próprio, tempo limite). O conteúdo é não confiável: nada é executado.
/// </summary>
public sealed class DocumentTextReader(IOptions<ExtractionOptions> options, ILogger<DocumentTextReader> logger) : IDocumentTextReader
{
    public async Task<DocumentText> ReadAsync(byte[] content, string mimeType, CancellationToken ct)
    {
        var o = options.Value;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(o.TimeoutSeconds));
        try
        {
            return mimeType switch
            {
                "application/pdf" => await ReadPdfAsync(content, o, timeout.Token),
                "image/png" or "image/jpeg" => await OcrAsync(content, mimeType == "image/png" ? ".png" : ".jpg", isPdf: false, o, timeout.Token),
                _ => DocumentText.Failed(ExtractionStatus.INDISPONIVEL),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return DocumentText.Failed(ExtractionStatus.TEMPO_ESGOTADO);
        }
    }

    private async Task<DocumentText> ReadPdfAsync(byte[] content, ExtractionOptions o, CancellationToken ct)
    {
        // PdfPig é síncrono e não cancelável: roda fora da thread do job e a espera respeita o tempo limite.
        var parsed = await Task.Run(() => ParsePdf(content, o.MaxPages), CancellationToken.None).WaitAsync(ct);
        if (parsed.Status != ExtractionStatus.CONCLUIDA)
        {
            return parsed;
        }

        if (parsed.Pages.Sum(p => p.Trim().Length) >= o.MinTextCharacters)
        {
            return parsed;
        }

        return await OcrAsync(content, ".pdf", isPdf: true, o, ct);
    }

    private DocumentText ParsePdf(byte[] content, int maxPages)
    {
        try
        {
            using var pdf = PdfDocument.Open(content);
            if (pdf.NumberOfPages > maxPages)
            {
                return DocumentText.Failed(ExtractionStatus.LIMITE_PAGINAS);
            }

            var pages = new List<string>(pdf.NumberOfPages);
            foreach (var page in pdf.GetPages())
            {
                pages.Add(ContentOrderTextExtractor.GetText(page));
            }

            return new DocumentText(ExtractionStatus.CONCLUIDA, pages, false);
        }
        catch (PdfDocumentEncryptedException)
        {
            return DocumentText.Failed(ExtractionStatus.PROTEGIDO);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // PDF corrompido pode lançar vários tipos (PdfDocumentFormatException, fontes, compressão).
            // Só o tipo vai para o log: a mensagem pode conter trechos do documento.
            logger.LogInformation("PDF ilegível ({ErrorType}).", ex.GetType().Name);
            return DocumentText.Failed(ExtractionStatus.ILEGIVEL);
        }
    }

    private async Task<DocumentText> OcrAsync(byte[] content, string extension, bool isPdf, ExtractionOptions o, CancellationToken ct)
    {
        if (!o.Ocr.Enabled)
        {
            return DocumentText.Failed(ExtractionStatus.SEM_TEXTO);
        }

        var dir = Directory.CreateTempSubdirectory("centralpay-ocr-");
        try
        {
            var input = Path.Combine(dir.FullName, "input" + extension);
            await File.WriteAllBytesAsync(input, content, ct);

            var images = new List<string>();
            if (isPdf)
            {
                var prefix = Path.Combine(dir.FullName, "page");
                var raster = await RunAsync(o.Ocr.PdftoppmPath, ["-r", o.Ocr.Dpi.ToString(System.Globalization.CultureInfo.InvariantCulture), "-png", "-f", "1", "-l", o.MaxPages.ToString(System.Globalization.CultureInfo.InvariantCulture), input, prefix], ct);
                if (raster is null)
                {
                    return DocumentText.Failed(ExtractionStatus.ILEGIVEL);
                }

                images.AddRange(Directory.GetFiles(dir.FullName, "page*.png").Order(StringComparer.Ordinal));
            }
            else
            {
                images.Add(input);
            }

            var pages = new List<string>(images.Count);
            foreach (var image in images)
            {
                var text = await RunAsync(o.Ocr.TesseractPath, [image, "stdout", "-l", o.Ocr.Languages], ct);
                if (text is null)
                {
                    return DocumentText.Failed(ExtractionStatus.ILEGIVEL);
                }

                pages.Add(text);
            }

            return pages.Sum(p => p.Trim().Length) >= o.MinTextCharacters
                ? new DocumentText(ExtractionStatus.CONCLUIDA, pages, true)
                : DocumentText.Failed(ExtractionStatus.SEM_TEXTO);
        }
        finally
        {
            try
            {
                dir.Delete(recursive: true);
            }
            catch (IOException)
            {
                // limpeza best-effort do temporário
            }
        }
    }

    /// <summary>Executa um processo sem shell; retorna a saída padrão, ou null se falhar ou não existir.</summary>
    private async Task<string?> RunAsync(string fileName, IReadOnlyList<string> args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
        };
        foreach (var a in args)
        {
            psi.ArgumentList.Add(a);
        }

        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            logger.LogWarning("OCR habilitado, mas {Tool} não foi encontrado.", Path.GetFileName(fileName));
            return null;
        }

        if (process is null)
        {
            return null;
        }

        using (process)
        {
            try
            {
                var stdout = process.StandardOutput.ReadToEndAsync(ct);
                var stderr = process.StandardError.ReadToEndAsync(ct);
                await process.WaitForExitAsync(ct);
                await stderr;
                return process.ExitCode == 0 ? await stdout : null;
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw;
            }
        }
    }
}
