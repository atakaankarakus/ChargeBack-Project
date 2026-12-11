namespace ChargebackCore.Services;

// Kural motorunun sayısal eşik değerleri artık ThresholdSettings/ThresholdService üzerinden
// ortak thresholds.json'dan okunuyor (dashboard'dan canlı değiştirilebilsin diye).
// Burada sadece reason code önek listeleri kalıyor — bunlar UI'dan düzenlenmiyor.
public static class DecisionThresholds
{
    // Reason code önekleri: kanıtla güçlü şekilde çözülebilen itiraz tipleri
    // (73: ürün/hizmet verilmedi, 74: tarif edildiği gibi değil, 75: taahhüt edilenden farklı,
    // 76: iade gerçekleşmedi, 80: ekstra ücret itirazı) — teslimat/iade belgesiyle netleşir.
    public static readonly string[] EvidenceDrivenReasonPrefixes = { "73", "74", "75", "76", "80" };

    // Reason code önekleri: fraud / yetkisiz işlem itirazları (71: kayıp/çalıntı kart,
    // 72: işlem onayım dışında ama kart kayıp değil) — belgeyle kolay kapanmaz.
    public static readonly string[] FraudReasonPrefixes = { "71", "72" };

    // Reason code önekleri: basit "belge tam mı" kontrolüyle çözülemeyecek kadar detaylı
    // çapraz kontrol gerektiren itirazlar (77: mükerrer işlem/başka yöntemle ödeme,
    // 82: ATM nakit çekim/karttan karta transfer itirazı) — tutar/belge durumu ne olursa
    // olsun otomatik lehe/aleyhe verilmez, Gri'ye düşer.
    public static readonly string[] InvestigationRequiredReasonPrefixes = { "77", "82" };
}
