using System.Collections.Generic;
using System.Globalization;
using System.Text;
using ChargebackCore.Models;

namespace ChargebackCore.Services;

public static class CsvExportService
{
    public static string BuildCsv(IEnumerable<ChargebackRecord> records)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Bölge,İşlem ID,Müşteri,Üye İş Yeri,Reason Code,Açıklama,Tutar,Temsil Süresi (gün),Belge Tam,Sonuç,Manuel Override");

        foreach (var r in records)
        {
            sb.AppendLine(string.Join(",",
                Escape(r.Zone.ToString()),
                Escape(r.TransactionId),
                Escape(r.CustomerId),
                Escape(r.MerchantId),
                Escape(r.ReasonCode),
                Escape(r.ReasonDescription),
                r.Amount.ToString(CultureInfo.InvariantCulture),
                r.RepresentmentDaysLeft.ToString(CultureInfo.InvariantCulture),
                r.DocumentationComplete.ToString(),
                Escape(r.OutcomeLabel),
                r.IsManualOverride.ToString()));
        }

        return sb.ToString();
    }

    private static string Escape(string value)
    {
        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
        {
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        return value;
    }
}
