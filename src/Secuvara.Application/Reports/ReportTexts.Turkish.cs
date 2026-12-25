using System.Globalization;
using Secuvara.Application.Testing;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Sensors;
using Secuvara.Domain.Testing;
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
        AttackKinds = new Dictionary<AttackKind, string>
        {
            [AttackKind.PortScan] = "Port taraması",
            [AttackKind.PasswordGuessing] = "Parola denemesi",
            [AttackKind.WebScan] = "Web sitesi taraması",
            [AttackKind.SqlInjection] = "SQL injection",
            [AttackKind.PathTraversal] = "Dizin aşımı",
            [AttackKind.SensitiveFile] = "Hassas dosya isteği",
            [AttackKind.FileUpload] = "Dosya yükleme",
            [AttackKind.CommandExecution] = "Komut çalıştırma",
            [AttackKind.NewAdministrator] = "Yeni yönetici",
            [AttackKind.Autostart] = "Yeni servis, görev, SSH anahtarı veya başka bir geri dönüş yolu",
            [AttackKind.GatewaySpoofing] = "Ağ geçidi taklidi (ARP)",
            [AttackKind.LogClearing] = "Log temizleme",
            [AttackKind.NewSourceLogin] = "Yeni bir kaynaktan giriş",
            [AttackKind.Other] = "Diğer",
        },
        ActionOutcomes = new Dictionary<ActionOutcome, string>
        {
            [ActionOutcome.Detected] = "Yakalandı",
            [ActionOutcome.OnlyOthers] = "Yalnızca başka bir şey fark edildi",
            [ActionOutcome.Missed] = "Kaçırıldı",
            [ActionOutcome.Waiting] = "Henüz belli değil",
        },
        MissReasons = new Dictionary<MissReason, string>
        {
            [MissReason.NoRule] = "Bunu arayan bir kural yok.",
            [MissReason.RuleOff] = "Bunun kuralı şu anda kapalı.",
            [MissReason.SourceOff] = "Bunun izini taşıyan bir log şu anda okunamıyor.",
            [MissReason.Excepted] = "Kuralın bir istisnası bunu kapsıyor olabilir.",
            [MissReason.DataDeleted] = "Değerlendirmek için çok eski: o dönemin olayları silindi.",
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
        AuthorizedTest = "İzinli test",
        PentestTitle = "Pentest karnesi",
        PentestName = "Test",
        PentestPeriod = "Dönem",
        PentestSources = "İzinli kaynaklar",
        PentestAuthorizedBy = "İzin veren",
        PentestScore = "{0} eylemden {1} tanesi yakalandı.",
        PentestNothingToJudge = "Henüz değerlendirilecek bir şey yok. Test ekibinin eylem listesini ekleyin.",
        PentestTime = "Zaman",
        PentestAction = "Eylem",
        PentestResult = "Sonuç",
        PentestBasis = "Dayanak",
        PentestLimits = "Secuvara neyi kaçırdığını kendiliğinden bilemez. Bu karne, test ekibinin listesini aynı andaki alarmlarla beş dakikalık payla karşılaştırır. Listede olmayan eylem sayılmaz.",
        TestSubject = "Deneme",
        TestBody = "Secuvara bu adrese posta gönderebiliyor.",
        WebhookTestBody = "Secuvara bu kanala yazabiliyor.",
    };
}
