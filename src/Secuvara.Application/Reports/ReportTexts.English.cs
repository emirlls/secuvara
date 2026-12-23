using System.Globalization;
using Secuvara.Domain.Detection;
using Secuvara.Domain.Incidents;
using Secuvara.Domain.Sensors;
using Level = Secuvara.Domain.Detection.Severity;

namespace Secuvara.Application.Reports;

internal sealed partial record ReportTexts
{
    private static ReportTexts English => new()
    {
        Culture = CultureInfo.GetCultureInfo("en-GB"),
        CsvSeparator = ',',
        Severities = new Dictionary<Level, string>
        {
            [Level.Low] = "Low",
            [Level.Medium] = "Medium",
            [Level.High] = "High",
            [Level.Critical] = "Critical",
        },
        Statuses = new Dictionary<IncidentStatus, string>
        {
            [IncidentStatus.New] = "New",
            [IncidentStatus.Investigating] = "Investigating",
            [IncidentStatus.Resolved] = "Resolved",
            [IncidentStatus.FalsePositive] = "False alarm",
        },
        Outcomes = new Dictionary<AttackOutcome, string>
        {
            [AttackOutcome.Unknown] = "Not known",
            [AttackOutcome.Attempted] = "Attempted",
            [AttackOutcome.LikelySucceeded] = "Probably succeeded",
            [AttackOutcome.Confirmed] = "Confirmed",
        },
        BlindSources = new Dictionary<SourceState, string>
        {
            [SourceState.PermissionDenied] = "{0}: the sensor is not allowed to read it.",
            [SourceState.NotFound] = "{0}: does not exist on this machine.",
            [SourceState.Failed] = "{0}: reading failed. The log of the sensor says why.",
        },
        Severity = "Severity",
        Incident = "Incident",
        Status = "Status",
        Outcome = "Outcome",
        Source = "Source",
        UnknownSource = "Not known",
        Host = "Machine",
        FirstSeen = "First activity",
        LastSeen = "Last activity",
        Rules = "Rules",
        WhatHappened = "What happened",
        WhatToDo = "What to do",
        OpenIncident = "Open incident {0} in the panel",
        FindIncident = "The evidence is in the panel, under incident {0}.",
        TimeZone = "All times are in {0}.",
        CombinedSubject = "{0} incidents",
        CombinedIntro = "So many incidents came at once that they share this mail. The limit of mails per hour is in the settings.",
        ReportTitle = "Security report",
        ReportPeriod = "{0} to {1}",
        NoIncidents = "No incident was seen in the watched sources.",
        NoCriticalIncidents = "No critical incident was seen in the watched sources.",
        CriticalIncidents = "Critical incidents: {0}. Deal with these first.",
        InPeriod = "In this period",
        OpenNow = "Open now",
        Highlights = "Most serious incidents",
        HighlightsShortened = "Showing {0} of {1}. The panel has all of them.",
        AttackTypes = "Kinds of attack",
        AttackType = "Kind",
        Incidents = "Incidents",
        Targets = "Most targeted services",
        Target = "Service",
        WindowsLogon = "Windows logon",
        Website = "Website ({0})",
        OpenWork = "Open work",
        NoOpenWork = "No incident is waiting for a decision.",
        OpenWorkCount = "Incidents waiting for a decision: {0}.",
        BlindSpots = "Blind spots",
        NoBlindSpots = "Every source that is set up could be read when this report was created.",
        SensorNeverConnected = "The sensor has not connected since the server started, so nothing is being watched.",
        SensorLost = "The sensor has stopped responding, so nothing is being watched.",
        VisibilityLost = "Times Secuvara lost sight of something in this period: {0}.",
        OnlyWatchedSources = "Secuvara only sees attacks that leave a trace in what it watches.",
        DigestHint = "This report also comes when nothing happened. If it stops coming, check whether Secuvara is running.",
        TestSubject = "Test",
        TestBody = "Secuvara can send mail to this address.",
    };
}
