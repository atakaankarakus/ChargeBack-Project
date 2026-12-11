namespace ChargebackCore.Services;

public class ThresholdSettings
{
    public int CriticalRepresentmentDays { get; set; } = 3;   // Bu süre veya altı: yetişme riski yüksek
    public int SafeRepresentmentDays { get; set; } = 7;        // Bu süre veya üstü: yeterli süre var
    public decimal HighAmount { get; set; } = 3000m;           // Bu tutar üstü: yüksek risk, otomatik yeşile izin verme
    public decimal LowAmount { get; set; } = 250m;             // Bu tutar altı: düşük risk
}
