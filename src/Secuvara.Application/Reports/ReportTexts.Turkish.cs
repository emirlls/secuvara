using System.Globalization;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Sensors;
using Level = Secuvara.Domain.Detection.Severity;

namespace Secuvara.Application.Reports;

internal sealed partial record ReportTexts
{
    private static ReportTexts Turkish => new()
    {
        Culture = CultureInfo.GetCultureInfo("tr-TR"),
        CsvSeparator = ';',
        Severities = new Dictionary<Level, string>
        {
            [Level.Low] = "Düşük",
            [Level.Medium] = "Orta",
            [Level.High] = "Yüksek",
            [Level.Critical] = "Kritik",
        },
        Statuses = new Dictionary<IncidentStatus, string>
        {
            [IncidentStatus.New] = "Yeni",
            [IncidentStatus.Investigating] = "İnceleniyor",
            [IncidentStatus.Resolved] = "Çözüldü",
            [IncidentStatus.FalsePositive] = "Yanlış alarm",
        },
        Outcomes = new Dictionary<AttackOutcome, string>
        {
            [AttackOutcome.Unknown] = "Bilinmiyor",
            [AttackOutcome.Attempted] = "Denendi",
            [AttackOutcome.LikelySucceeded] = "Muhtemelen başarılı",
            [AttackOutcome.Confirmed] = "Doğrulandı",
        },
        BlindSources = new Dictionary<SourceState, string>
        {
            [SourceState.PermissionDenied] = "{0}: sensörün okuma yetkisi yok.",
            [SourceState.NotFound] = "{0}: bu makinede yok.",
            [SourceState.Failed] = "{0}: okuma başarısız. Nedeni sensörün günlüğünde yazar.",
        },
        Severity = "Önem",
        Incident = "Olay",
        Status = "Durum",
        Outcome = "Sonuç",
        Source = "Kaynak",
        UnknownSource = "Bilinmiyor",
        Host = "Makine",
        FirstSeen = "İlk hareket",
        LastSeen = "Son hareket",
        Rules = "Kurallar",
        WhatHappened = "Ne oldu",
        WhatToDo = "Ne yapmalı",
        OpenIncident = "{0} numaralı olayı panelde aç",
        FindIncident = "Kanıtlar panelde, {0} numaralı olayda.",
        TimeZone = "Tüm saatler {0} saat dilimindedir.",
        CombinedSubject = "{0} olay",
        CombinedIntro = "Aynı anda çok sayıda olay geldiği için hepsi bu postada toplandı. Saatlik posta sınırı ayarlardadır.",
        ReportTitle = "Güvenlik raporu",
        ReportPeriod = "{0} ile {1} arası",
        NoIncidents = "İzlenen kaynaklarda olay görülmedi.",
        NoCriticalIncidents = "İzlenen kaynaklarda kritik olay görülmedi.",
        CriticalIncidents = "Kritik olay sayısı: {0}. Önce bunlarla ilgilenin.",
        InPeriod = "Bu dönemde",
        OpenNow = "Şu an açık",
        Highlights = "En önemli olaylar",
        HighlightsShortened = "{1} olaydan {0} tanesi gösteriliyor. Tamamı paneldedir.",
        AttackTypes = "Saldırı türleri",
        AttackType = "Tür",
        Incidents = "Olay sayısı",
        Targets = "En çok hedef alınan hizmetler",
        Target = "Hizmet",
        WindowsLogon = "Windows oturum açma",
        Website = "Web sitesi ({0})",
        OpenWork = "Açık işler",
        NoOpenWork = "Karar bekleyen olay yok.",
        OpenWorkCount = "Karar bekleyen olay sayısı: {0}.",
        BlindSpots = "Kör noktalar",
        NoBlindSpots = "Bu rapor hazırlanırken yapılandırılmış tüm kaynaklar okunabiliyordu.",
        SensorNeverConnected = "Sensör, sunucu başladığından beri bağlanmadı. Şu anda hiçbir şey izlenmiyor.",
        SensorLost = "Sensör yanıt vermiyor. Şu anda hiçbir şey izlenmiyor.",
        VisibilityLost = "Bu dönemde görüşün kaybolduğu olay sayısı: {0}.",
        OnlyWatchedSources = "Secuvara yalnızca izlediği kaynaklarda iz bırakan saldırıları görebilir.",
        DigestHint = "Bu rapor hiçbir şey olmasa da gelir. Gelmemeye başlarsa Secuvara'nın çalışıp çalışmadığını kontrol edin.",
        TestSubject = "Deneme",
        TestBody = "Secuvara bu adrese posta gönderebiliyor.",
    };
}
