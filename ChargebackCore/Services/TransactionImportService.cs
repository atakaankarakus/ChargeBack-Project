using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

// Kullanıcının hazırladığı bir .txt/.csv dosyasından toplu işlem içeri aktarır.
// Beklenen format: virgülle ayrılmış, ilk satır başlık (kolon sırası önemli değil,
// büyük/küçük harf duyarsız). Zorunlu kolonlar: CustomerId, MerchantId, ReasonCode, Amount.
// Diğerleri (TransactionId, ReasonDescription, ProductCategory, ChargebackDate,
// RepresentmentDaysLeft, DocumentationComplete) verilmezse makul varsayılanlarla doldurulur.
public static class TransactionImportService
{
    public const string TemplateHeader =
        "CustomerId,MerchantId,ReasonCode,ReasonDescription,ProductCategory,Amount,RepresentmentDaysLeft,DocumentationComplete";

    public const string TemplateExampleRow =
        "cust_101,merch_12,04,\"Ürün/hizmet tarif edildiği gibi değildi, kusurlu, eksik veya hasarlı.\",elektronik,1250.50,15,true";

    public record ImportResult(List<ChargebackRecord> Records, List<string> Errors);

    private static readonly Random Rng = new();

    public static ImportResult ParseText(string text)
    {
        var records = new List<ChargebackRecord>();
        var errors = new List<string>();

        var lines = text.Replace("\r\n", "\n").Split('\n')
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .ToList();

        if (lines.Count == 0)
        {
            errors.Add("Dosya boş.");
            return new ImportResult(records, errors);
        }

        var header = SplitCsvLine(lines[0]).Select(h => h.Trim().ToLowerInvariant()).ToList();
        var colIndex = new Dictionary<string, int>();
        for (int i = 0; i < header.Count; i++) colIndex[header[i]] = i;

        bool RequireColumns(params string[] names)
            => names.All(colIndex.ContainsKey);

        if (!RequireColumns("customerid", "merchantid", "reasoncode", "amount"))
        {
            errors.Add("Başlık satırında zorunlu kolonlar eksik: CustomerId, MerchantId, ReasonCode, Amount.");
            return new ImportResult(records, errors);
        }

        string? Get(List<string> cells, string col)
            => colIndex.TryGetValue(col, out var idx) && idx < cells.Count ? cells[idx].Trim() : null;

        for (int lineNo = 1; lineNo < lines.Count; lineNo++)
        {
            var cells = SplitCsvLine(lines[lineNo]);
            var rowNumber = lineNo + 1;

            var customerId = Get(cells, "customerid");
            var merchantId = Get(cells, "merchantid");
            var reasonCode = Get(cells, "reasoncode");
            var amountRaw = Get(cells, "amount");

            if (string.IsNullOrWhiteSpace(customerId) || string.IsNullOrWhiteSpace(merchantId) || string.IsNullOrWhiteSpace(reasonCode))
            {
                errors.Add($"Satır {rowNumber}: CustomerId/MerchantId/ReasonCode boş olamaz, atlandı.");
                continue;
            }

            if (!decimal.TryParse(amountRaw, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
            {
                errors.Add($"Satır {rowNumber}: Amount ('{amountRaw}') sayı olarak okunamadı, atlandı.");
                continue;
            }

            var representmentDaysRaw = Get(cells, "representmentdaysleft");
            if (!int.TryParse(representmentDaysRaw, out var representmentDays))
            {
                representmentDays = 14;
            }

            var docCompleteRaw = Get(cells, "documentationcomplete");
            var documentationComplete = bool.TryParse(docCompleteRaw, out var doc) && doc;

            var chargebackDateRaw = Get(cells, "chargebackdate");
            if (!DateTime.TryParse(chargebackDateRaw, CultureInfo.InvariantCulture, DateTimeStyles.None, out var chargebackDate))
            {
                chargebackDate = DateTime.Today;
            }

            var transactionId = Get(cells, "transactionid");
            if (string.IsNullOrWhiteSpace(transactionId))
            {
                transactionId = $"txn_{Rng.Next(100000, 999999)}";
            }

            records.Add(new ChargebackRecord
            {
                TransactionId = transactionId,
                CustomerId = customerId,
                MerchantId = merchantId,
                ReasonCode = reasonCode,
                ReasonDescription = Get(cells, "reasondescription") ?? "",
                ProductCategory = string.IsNullOrWhiteSpace(Get(cells, "productcategory")) ? "genel" : Get(cells, "productcategory")!,
                Amount = amount,
                ChargebackDate = chargebackDate,
                RepresentmentDaysLeft = representmentDays,
                DocumentationComplete = documentationComplete
            });
        }

        return new ImportResult(records, errors);
    }

    public static void AddToIncoming(List<ChargebackRecord> newRecords)
    {
        SharedDataPaths.EnsureSeedData();

        List<ChargebackRecord> existing = File.Exists(SharedDataPaths.IncomingTransactionsPath)
            ? JsonTransactionReader.ReadFromFile(SharedDataPaths.IncomingTransactionsPath)
            : new List<ChargebackRecord>();

        existing.AddRange(newRecords);
        JsonTransactionReader.WriteToFile(SharedDataPaths.IncomingTransactionsPath, existing);
    }

    // Basit CSV satır ayırıcı: tırnak içindeki virgülleri korur.
    private static List<string> SplitCsvLine(string line)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') { inQuotes = false; }
                else { current.Append(c); }
            }
            else
            {
                if (c == '"') { inQuotes = true; }
                else if (c == ',') { result.Add(current.ToString()); current.Clear(); }
                else { current.Append(c); }
            }
        }
        result.Add(current.ToString());
        return result;
    }
}
