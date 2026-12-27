using System.Globalization;
using System.Resources;
using System.Runtime.CompilerServices;

namespace Secuvara.Cli.Resources;

/// <summary>Texts in the language of the current user.</summary>
internal static class Text
{
    public static string Address => Get();

    public static string Advice => Get();

    public static string Allowed => Get();

    public static string AlreadyJoined => Get();

    public static string ApprovalNotFoundFormat => Get();

    public static string ApprovedBy => Get();

    public static string ApprovedGateway => Get();

    public static string AskAdministrator => Get();

    public static string AskLanguage => Get();

    public static string AskMailPort => Get();

    public static string AskMailSecurity => Get();

    public static string AskMailSender => Get();

    public static string AskMailServer => Get();

    public static string AskMailUser => Get();

    public static string AskRecipient => Get();

    public static string AskUpdates => Get();

    public static string AuthorizedTest => Get();

    public static string BackupCreateDescription => Get();

    public static string BackupDescription => Get();

    public static string BackupFileDescription => Get();

    public static string BackupInterrupted => Get();

    public static string BackupRefused => Get();

    public static string BackupRestored => Get();

    public static string BackupRestoreDescription => Get();

    public static string BackupSavedFormat => Get();

    public static string BlockAddDescription => Get();

    public static string BlockAdded => Get();

    public static string BlockAddedNowhere => Get();

    public static string BlockAddressDescription => Get();

    public static string BlockBy => Get();

    public static string BlockDescription => Get();

    public static string BlockDisabled => Get();

    public static string BlockDisableDescription => Get();

    public static string BlockEnabled => Get();

    public static string BlockEnableDescription => Get();

    public static string BlockHoursDescriptionFormat => Get();

    public static string BlockInForce => Get();

    public static string BlockInternal => Get();

    public static string BlockInvalidAddress => Get();

    public static string BlockListDescription => Get();

    public static string BlockMachine => Get();

    public static string BlockNotFoundFormat => Get();

    public static string BlockNowhere => Get();

    public static string BlockOwn => Get();

    public static string BlockRemoved => Get();

    public static string BlockRemoveDescription => Get();

    public static string BlockState => Get();

    public static string BlockStateFailed => Get();

    public static string BlockStateLost => Get();

    public static string BlockStateNoFirewall => Get();

    public static string BlockStateTurnedOff => Get();

    public static string BlockStateWorking => Get();

    public static string BlockTooMany => Get();

    public static string BlockTrusted => Get();

    public static string BlockUntil => Get();

    public static string Canceled => Get();

    public static string CannotReadFileFormat => Get();

    public static string CannotReadTextFileFormat => Get();

    public static string CannotWriteFileFormat => Get();

    public static string ClockWrongFormat => Get();

    public static string Confidence => Get();

    public static string ConfidenceHigh => Get();

    public static string ConfidenceLow => Get();

    public static string ConfidenceMedium => Get();

    public static string ConfigDescription => Get();

    public static string ConfigExportDescription => Get();

    public static string ConfigFileDescription => Get();

    public static string ConfigFolder => Get();

    public static string ConfigGetDescription => Get();

    public static string ConfigImportDescription => Get();

    public static string ConfigSetDescription => Get();

    public static string ConfigShowDescription => Get();

    public static string ConfigValidateDescription => Get();

    public static string ConfigValidateFileDescription => Get();

    public static string ConfirmBlockEnable => Get();

    public static string ConfirmDeleteFormat => Get();

    public static string ConfirmImportFormat => Get();

    public static string ConfirmJoinFormat => Get();

    public static string ConfirmLeave => Get();

    public static string ConfirmPromptFormat => Get();

    public static string ConfirmRestoreFormat => Get();

    public static string ConfirmRevokeFormat => Get();

    public static string ConfirmWord => Get();

    public static string Daily => Get();

    public static string DataDeleted => Get();

    public static string DataDeleteDescription => Get();

    public static string DataDescription => Get();

    public static string DataFolder => Get();

    public static string Detail => Get();

    public static string DetailSummary => Get();

    public static string DetailTechnical => Get();

    public static string DeviceLastMessageFormat => Get();

    public static string DeviceNotListening => Get();

    public static string DeviceSilent => Get();

    public static string Digest => Get();

    public static string Disabled => Get();

    public static string DiskFreeFormat => Get();

    public static string DiskSpace => Get();

    public static string DoctorDescription => Get();

    public static string DoctorSummaryFormat => Get();

    public static string Enabled => Get();

    public static string EvidenceFormat => Get();

    public static string Exception => Get();

    public static string ExceptionAddDescription => Get();

    public static string ExceptionAlreadyExpired => Get();

    public static string ExceptionBy => Get();

    public static string ExceptionDescription => Get();

    public static string ExceptionEnd => Get();

    public static string ExceptionExpired => Get();

    public static string ExceptionIdDescription => Get();

    public static string ExceptionListDescription => Get();

    public static string ExceptionNotFoundFormat => Get();

    public static string ExceptionReason => Get();

    public static string ExceptionReasonDescription => Get();

    public static string ExceptionRemoveDescription => Get();

    public static string Exceptions => Get();

    public static string ExceptionSourceDescription => Get();

    public static string ExceptionTargetDescription => Get();

    public static string ExceptionUntilDescription => Get();

    public static string ExceptionUserDescription => Get();

    public static string FailureCertificateRefused => Get();

    public static string FailureDemo => Get();

    public static string FailureEncryptionUnavailable => Get();

    public static string FailureMessageRefused => Get();

    public static string FailurePasswordMissing => Get();

    public static string FailurePasswordNeedsEncryption => Get();

    public static string FailureRecipientRefused => Get();

    public static string FailureSenderRefused => Get();

    public static string FailureSignInRefused => Get();

    public static string FailureUnreachable => Get();

    public static string FileExistsFormat => Get();

    public static string FindingGood => Get();

    public static string FindingProblem => Get();

    public static string FindingWarning => Get();

    public static string FolderMissingFormat => Get();

    public static string FolderOpenFormat => Get();

    public static string Gateway => Get();

    public static string GatewayAddressDescription => Get();

    public static string GatewayApproved => Get();

    public static string GatewayAwaitingApproval => Get();

    public static string GatewayMacDescription => Get();

    public static string GatewayNotFoundFormat => Get();

    public static string GatewayUnexpected => Get();

    public static string Host => Get();

    public static string Immediate => Get();

    public static string Incident => Get();

    public static string IncidentId => Get();

    public static string IncidentIdDescription => Get();

    public static string IncidentNotFoundFormat => Get();

    public static string IncidentsDescription => Get();

    public static string IncidentsListDescription => Get();

    public static string IncidentsShowDescription => Get();

    public static string Interface => Get();

    public static string InvalidActionLineFormat => Get();

    public static string InvalidAddressFormat => Get();

    public static string InvalidExceptionSource => Get();

    public static string InvalidExceptionTarget => Get();

    public static string InvalidFileFormat => Get();

    public static string InvalidJoinCode => Get();

    public static string InvalidLimitFormat => Get();

    public static string InvalidMacFormat => Get();

    public static string InvalidPentestActionFormat => Get();

    public static string InvalidPentestName => Get();

    public static string InvalidPentestPeriod => Get();

    public static string InvalidPentestSources => Get();

    public static string InvalidPeriodFormat => Get();

    public static string InvalidRecipient => Get();

    public static string InvalidSensorNameFormat => Get();

    public static string InvalidServerAddressFormat => Get();

    public static string InvalidThreshold => Get();

    public static string InvalidTimeFormat => Get();

    public static string InvalidUserName => Get();

    public static string InvalidValueFormat => Get();

    public static string InvalidWait => Get();

    public static string JoinCodeLabel => Get();

    public static string JoinCodePrompt => Get();

    public static string JoinCodeRefused => Get();

    public static string JoinDescription => Get();

    public static string JoinedElsewhere => Get();

    public static string JoinedFormat => Get();

    public static string JoinInstructionsFormat => Get();

    public static string JoinServerDescription => Get();

    public static string JoinServerUnreachableFormat => Get();

    public static string JsonOptionDescription => Get();

    public static string Key => Get();

    public static string LanguageOptionDescription => Get();

    public static string LanguageTitle => Get();

    public static string LastAdministrator => Get();

    public static string LastSeenFormat => Get();

    public static string LastSeenLabel => Get();

    public static string LastSeenTitle => Get();

    public static string LeaveDescription => Get();

    public static string Left => Get();

    public static string LimitOptionDescription => Get();

    public static string Mac => Get();

    public static string Machine => Get();

    public static string MailConfigured => Get();

    public static string MailCreated => Get();

    public static string MailEncryption => Get();

    public static string MailFailed => Get();

    public static string MailNotConfigured => Get();

    public static string MailNotConfiguredHint => Get();

    public static string MailPassword => Get();

    public static string MailPasswordNone => Get();

    public static string MailPasswordPrompt => Get();

    public static string MailPasswordStored => Get();

    public static string MailSent => Get();

    public static string MailServer => Get();

    public static string MailSubject => Get();

    public static string MailWaiting => Get();

    public static string Mfa => Get();

    public static string MfaResetFormat => Get();

    public static string NetworkApproveDescription => Get();

    public static string NetworkDescription => Get();

    public static string NetworkEmpty => Get();

    public static string NetworkMachineDescription => Get();

    public static string NetworkRevokeDescription => Get();

    public static string NetworkShowDescription => Get();

    public static string Never => Get();

    public static string NewerVersionFormat => Get();

    public static string NoAdministrator => Get();

    public static string NoBlocks => Get();

    public static string NobodyAnswers => Get();

    public static string NoDifferences => Get();

    public static string NoExceptionReason => Get();

    public static string NoExceptions => Get();

    public static string NoIncidents => Get();

    public static string NoPentestActions => Get();

    public static string NoPentests => Get();

    public static string NoRecipients => Get();

    public static string NoSensors => Get();

    public static string NotAcceptedFormat => Get();

    public static string NothingExcepted => Get();

    public static string NoThreatLists => Get();

    public static string NotJoined => Get();

    public static string NotListening => Get();

    public static string NoUsers => Get();

    public static string Now => Get();

    public static string NoWebhooks => Get();

    public static string Outcome => Get();

    public static string OutcomeAttempted => Get();

    public static string OutcomeConfirmed => Get();

    public static string OutcomeLikelySucceeded => Get();

    public static string PasswordAgainPrompt => Get();

    public static string PasswordEmpty => Get();

    public static string PasswordPrompt => Get();

    public static string PasswordRefused => Get();

    public static string PasswordsDiffer => Get();

    public static string PentestCreateDescription => Get();

    public static string PentestCreatedFormat => Get();

    public static string PentestDescription => Get();

    public static string PentestFileDescription => Get();

    public static string PentestFrom => Get();

    public static string PentestFromDescription => Get();

    public static string PentestIdDescription => Get();

    public static string PentestImportDescription => Get();

    public static string PentestImportedFormat => Get();

    public static string PentestListDescription => Get();

    public static string PentestName => Get();

    public static string PentestNameDescription => Get();

    public static string PentestNotFoundFormat => Get();

    public static string PentestOutputDescription => Get();

    public static string PentestRemoved => Get();

    public static string PentestRemoveDescription => Get();

    public static string PentestShowDescription => Get();

    public static string PentestSourceDescription => Get();

    public static string PentestTo => Get();

    public static string PentestToDescription => Get();

    public static string Period => Get();

    public static string PermissionDenied => Get();

    public static string Recipient => Get();

    public static string RecipientAddressDescription => Get();

    public static string RecipientDescription => Get();

    public static string RecipientDetailDescription => Get();

    public static string RecipientDigestDescription => Get();

    public static string RecipientImmediateDescription => Get();

    public static string RecipientListDescription => Get();

    public static string RecipientName => Get();

    public static string RecipientNameDescription => Get();

    public static string RecipientNotFoundFormat => Get();

    public static string RecipientRemoved => Get();

    public static string RecipientRemoveDescription => Get();

    public static string RecipientSetDescription => Get();

    public static string RelatedIncidents => Get();

    public static string ReportDescription => Get();

    public static string ReportFormatDescription => Get();

    public static string ReportGenerateDescription => Get();

    public static string ReportOutputDescription => Get();

    public static string ReportPeriodDescription => Get();

    public static string ReportSavedFormat => Get();

    public static string ReportsToFormat => Get();

    public static string Role => Get();

    public static string RoleAdministrator => Get();

    public static string RoleAnalyst => Get();

    public static string RoleViewer => Get();

    public static string RootDescription => Get();

    public static string Rule => Get();

    public static string RuleCountDescription => Get();

    public static string RuleDisableDescription => Get();

    public static string RuleEnableDescription => Get();

    public static string RuleFileDescription => Get();

    public static string RuleHasNoThreshold => Get();

    public static string RuleIdDescription => Get();

    public static string RuleMinutesDescription => Get();

    public static string RuleNotFoundFormat => Get();

    public static string RuleResetDescription => Get();

    public static string RulesDescription => Get();

    public static string RulesListDescription => Get();

    public static string RuleThresholdDescription => Get();

    public static string RuleThresholdFormat => Get();

    public static string RuleThresholdUsage => Get();

    public static string RuleValid => Get();

    public static string RuleValidateDescription => Get();

    public static string Saved => Get();

    public static string SelfTestDescription => Get();

    public static string SelfTestDetectedFormat => Get();

    public static string SelfTestLimits => Get();

    public static string SelfTestLogin => Get();

    public static string SelfTestMissed => Get();

    public static string SelfTestNoLogin => Get();

    public static string SelfTestNoRuleFormat => Get();

    public static string SelfTestNotLeft => Get();

    public static string SelfTestNoWebsite => Get();

    public static string SelfTestReplaced => Get();

    public static string SelfTestRunning => Get();

    public static string SelfTestSeenFormat => Get();

    public static string SelfTestWaitDescription => Get();

    public static string SelfTestWebsite => Get();

    public static string Sensor => Get();

    public static string SensorConnected => Get();

    public static string SensorLost => Get();

    public static string SensorNameDescription => Get();

    public static string SensorNameTakenFormat => Get();

    public static string SensorNeverConnected => Get();

    public static string SensorNotFoundFormat => Get();

    public static string SensorRevokedFormat => Get();

    public static string SensorsAddDescription => Get();

    public static string SensorsDescription => Get();

    public static string SensorService => Get();

    public static string SensorsListDescription => Get();

    public static string SensorsRevokeDescription => Get();

    public static string Server => Get();

    public static string ServerError => Get();

    public static string ServerPlaceholder => Get();

    public static string ServerRunning => Get();

    public static string ServerService => Get();

    public static string ServerUnreachable => Get();

    public static string ServiceDescription => Get();

    public static string ServiceFailedFormat => Get();

    public static string ServiceRunning => Get();

    public static string ServiceStartDescription => Get();

    public static string ServiceStatusDescription => Get();

    public static string ServiceStopDescription => Get();

    public static string ServiceStopped => Get();

    public static string SettingKeyDescription => Get();

    public static string SettingNotFoundFormat => Get();

    public static string SettingsConflict => Get();

    public static string SettingValueDescription => Get();

    public static string SetupCodeDescription => Get();

    public static string SetupCodeFormat => Get();

    public static string SetupDescription => Get();

    public static string SetupDoneFormat => Get();

    public static string SetupFileDescription => Get();

    public static string SetupMail => Get();

    public static string SetupWelcome => Get();

    public static string Severity => Get();

    public static string SeverityCritical => Get();

    public static string SeverityHigh => Get();

    public static string SeverityLow => Get();

    public static string SeverityMedium => Get();

    public static string SinceFormat => Get();

    public static string SmtpDeletePasswordDescription => Get();

    public static string SmtpDescription => Get();

    public static string SmtpSetPasswordDescription => Get();

    public static string SmtpStatusDescription => Get();

    public static string SmtpTestDescription => Get();

    public static string SmtpTestToDescription => Get();

    public static string Source => Get();

    public static string SourceFailed => Get();

    public static string SourceNotConfigured => Get();

    public static string SourceNotFound => Get();

    public static string SourcePermissionDenied => Get();

    public static string SourceStarting => Get();

    public static string SourceTurnedOff => Get();

    public static string SourceWorking => Get();

    public static string StageAccess => Get();

    public static string StageAccessAttempt => Get();

    public static string StageImpact => Get();

    public static string StageNone => Get();

    public static string StagePersistence => Get();

    public static string StageReconnaissance => Get();

    public static string StartupFile => Get();

    public static string StartupFileMissingFormat => Get();

    public static string StartupFileValidFormat => Get();

    public static string State => Get();

    public static string StatusDescription => Get();

    public static string Storage => Get();

    public static string StorageUsedFormat => Get();

    public static string TestSentFormat => Get();

    public static string Then => Get();

    public static string ThreatListAddressDescription => Get();

    public static string ThreatListDescription => Get();

    public static string ThreatListEntries => Get();

    public static string ThreatListFailureNotAList => Get();

    public static string ThreatListFailureRefused => Get();

    public static string ThreatListFailureTooLarge => Get();

    public static string ThreatListListDescription => Get();

    public static string ThreatListNameDescription => Get();

    public static string ThreatListNotFoundFormat => Get();

    public static string ThreatListNotUpdatedFormat => Get();

    public static string ThreatListProblem => Get();

    public static string ThreatListRemoved => Get();

    public static string ThreatListRemoveDescription => Get();

    public static string ThreatListSetDescription => Get();

    public static string ThreatListTooMany => Get();

    public static string ThreatListUpdatedAt => Get();

    public static string ThreatListUpdateDescription => Get();

    public static string ThreatListUpdatedFormat => Get();

    public static string Threshold => Get();

    public static string TooManyExceptions => Get();

    public static string TooManyPentests => Get();

    public static string TooManyRecipients => Get();

    public static string Unknown => Get();

    public static string UnknownSchemaVersionFormat => Get();

    public static string UsageHint => Get();

    public static string User => Get();

    public static string UserCreateDescription => Get();

    public static string UserDescription => Get();

    public static string UserDisableDescription => Get();

    public static string UserEnableDescription => Get();

    public static string UserKeptFormat => Get();

    public static string UserListDescription => Get();

    public static string UserNameDescription => Get();

    public static string UserNameTakenFormat => Get();

    public static string UserNotFoundFormat => Get();

    public static string UserResetMfaDescription => Get();

    public static string UserRoleDescription => Get();

    public static string Value => Get();

    public static string WeakPassword => Get();

    public static string WebhookAddressPrompt => Get();

    public static string WebhookDescription => Get();

    public static string WebhookFailureAddressMissing => Get();

    public static string WebhookFailureCertificateRefused => Get();

    public static string WebhookFailureDemo => Get();

    public static string WebhookFailureRefused => Get();

    public static string WebhookFailureUnreachable => Get();

    public static string WebhookImmediateDescription => Get();

    public static string WebhookInvalid => Get();

    public static string WebhookInvalidAddress => Get();

    public static string WebhookInvalidName => Get();

    public static string WebhookKind => Get();

    public static string WebhookKindDescription => Get();

    public static string WebhookKindMissing => Get();

    public static string WebhookLastSent => Get();

    public static string WebhookListDescription => Get();

    public static string WebhookNameDescription => Get();

    public static string WebhookNewAddressDescription => Get();

    public static string WebhookNotFoundFormat => Get();

    public static string WebhookRemoved => Get();

    public static string WebhookRemoveDescription => Get();

    public static string WebhookSetDescription => Get();

    public static string WebhookTestDescription => Get();

    public static string WebhookTestSent => Get();

    public static string WebhookTooMany => Get();

    public static string Weekly => Get();

    public static string YesDescription => Get();

    internal static ResourceManager Resources { get; } = new(typeof(Text));

    public static string ApprovalNotFound(string address) =>
        string.Format(CultureInfo.CurrentCulture, ApprovalNotFoundFormat, address);

    public static string GatewayNotFound(string address) =>
        string.Format(CultureInfo.CurrentCulture, GatewayNotFoundFormat, address);

    public static string Since(string time) => string.Format(CultureInfo.CurrentCulture, SinceFormat, time);

    public static string NewerVersion(string version, string page) =>
        string.Format(CultureInfo.CurrentCulture, NewerVersionFormat, version, page);

    public static string DeviceLastMessage(string time) =>
        string.Format(CultureInfo.CurrentCulture, DeviceLastMessageFormat, time);

    public static string LastSeen(string time) => string.Format(CultureInfo.CurrentCulture, LastSeenFormat, time);

    public static string Evidence(int shown, int total) =>
        string.Format(CultureInfo.CurrentCulture, EvidenceFormat, shown, total);

    public static string IncidentNotFound(long id) =>
        string.Format(CultureInfo.CurrentCulture, IncidentNotFoundFormat, id);

    public static string InvalidLimit(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, InvalidLimitFormat, maximum);

    public static string InvalidValue(string key, string allowed) =>
        string.Format(CultureInfo.CurrentCulture, InvalidValueFormat, key, allowed);

    public static string InvalidMac(string mac) =>
        string.Format(CultureInfo.CurrentCulture, InvalidMacFormat, mac);

    public static string MfaReset(string name) =>
        string.Format(CultureInfo.CurrentCulture, MfaResetFormat, name);

    public static string ExceptionNotFound(int id) =>
        string.Format(CultureInfo.CurrentCulture, ExceptionNotFoundFormat, id);

    public static string RuleThreshold(int count, int minutes) =>
        string.Format(CultureInfo.CurrentCulture, RuleThresholdFormat, count, minutes);

    public static string RuleNotFound(string id) =>
        string.Format(CultureInfo.CurrentCulture, RuleNotFoundFormat, id);

    public static string SettingNotFound(string key) =>
        string.Format(CultureInfo.CurrentCulture, SettingNotFoundFormat, key);

    public static string SetupCode(string address, int minutes) =>
        string.Format(CultureInfo.CurrentCulture, SetupCodeFormat, address, minutes);

    public static string UserNotFound(string name) =>
        string.Format(CultureInfo.CurrentCulture, UserNotFoundFormat, name);

    public static string CannotWriteFile(string path) =>
        string.Format(CultureInfo.CurrentCulture, CannotWriteFileFormat, path);

    public static string InvalidAddress(string address) =>
        string.Format(CultureInfo.CurrentCulture, InvalidAddressFormat, address);

    public static string InvalidPeriod(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, InvalidPeriodFormat, maximum);

    public static string RecipientNotFound(string address) =>
        string.Format(CultureInfo.CurrentCulture, RecipientNotFoundFormat, address);

    public static string WebhookNotFound(string name) =>
        string.Format(CultureInfo.CurrentCulture, WebhookNotFoundFormat, name);

    public static string ReportSaved(string path) =>
        string.Format(CultureInfo.CurrentCulture, ReportSavedFormat, path);

    public static string TestSent(string address) =>
        string.Format(CultureInfo.CurrentCulture, TestSentFormat, address);

    public static string BackupSaved(string path) =>
        string.Format(CultureInfo.CurrentCulture, BackupSavedFormat, path);

    public static string CannotReadFile(string path) =>
        string.Format(CultureInfo.CurrentCulture, CannotReadFileFormat, path);

    public static string ConfirmDelete(string directory) =>
        string.Format(CultureInfo.CurrentCulture, ConfirmDeleteFormat, directory);

    public static string ConfirmPrompt(string word) =>
        string.Format(CultureInfo.CurrentCulture, ConfirmPromptFormat, word);

    public static string ConfirmRestore(string path) =>
        string.Format(CultureInfo.CurrentCulture, ConfirmRestoreFormat, path);

    public static string FileExists(string path) =>
        string.Format(CultureInfo.CurrentCulture, FileExistsFormat, path);

    public static string ServiceFailed(string name) =>
        string.Format(CultureInfo.CurrentCulture, ServiceFailedFormat, name);

    public static string CannotReadTextFile(string path) =>
        string.Format(CultureInfo.CurrentCulture, CannotReadTextFileFormat, path);

    public static string InvalidActionLine(int line) =>
        string.Format(CultureInfo.CurrentCulture, InvalidActionLineFormat, line);

    public static string InvalidPentestAction(string description) =>
        string.Format(CultureInfo.CurrentCulture, InvalidPentestActionFormat, description);

    public static string InvalidTime(string text) =>
        string.Format(CultureInfo.CurrentCulture, InvalidTimeFormat, text);

    public static string PentestCreated(long id) =>
        string.Format(CultureInfo.CurrentCulture, PentestCreatedFormat, id);

    public static string PentestImported(int count) =>
        string.Format(CultureInfo.CurrentCulture, PentestImportedFormat, count);

    public static string PentestNotFound(long id) =>
        string.Format(CultureInfo.CurrentCulture, PentestNotFoundFormat, id);

    public static string SelfTestDetected(string source, string rules) =>
        string.Format(CultureInfo.CurrentCulture, SelfTestDetectedFormat, source, rules);

    public static string SelfTestNoRule(string source) =>
        string.Format(CultureInfo.CurrentCulture, SelfTestNoRuleFormat, source);

    public static string SelfTestSeen(string source) =>
        string.Format(CultureInfo.CurrentCulture, SelfTestSeenFormat, source);

    public static string ClockWrong(int seconds) => string.Format(CultureInfo.CurrentCulture, ClockWrongFormat, seconds);

    public static string ConfirmJoin(string server) => string.Format(CultureInfo.CurrentCulture, ConfirmJoinFormat, server);

    public static string ConfirmRevoke(string name) => string.Format(CultureInfo.CurrentCulture, ConfirmRevokeFormat, name);

    public static string InvalidSensorName(string name) =>
        string.Format(CultureInfo.CurrentCulture, InvalidSensorNameFormat, name);

    public static string InvalidServerAddress(string address) =>
        string.Format(CultureInfo.CurrentCulture, InvalidServerAddressFormat, address);

    public static string JoinInstructions(int minutes) =>
        string.Format(CultureInfo.CurrentCulture, JoinInstructionsFormat, minutes);

    public static string JoinServerUnreachable(string server) =>
        string.Format(CultureInfo.CurrentCulture, JoinServerUnreachableFormat, server);

    public static string Joined(string server, string name) =>
        string.Format(CultureInfo.CurrentCulture, JoinedFormat, server, name);

    public static string NotAccepted(string server) => string.Format(CultureInfo.CurrentCulture, NotAcceptedFormat, server);

    public static string ReportsTo(string server) => string.Format(CultureInfo.CurrentCulture, ReportsToFormat, server);

    public static string SensorNameTaken(string name) =>
        string.Format(CultureInfo.CurrentCulture, SensorNameTakenFormat, name);

    public static string SensorNotFound(string name) =>
        string.Format(CultureInfo.CurrentCulture, SensorNotFoundFormat, name);

    public static string SensorRevoked(string name) => string.Format(CultureInfo.CurrentCulture, SensorRevokedFormat, name);

    public static string ConfirmImport(int count) =>
        string.Format(CultureInfo.CurrentCulture, ConfirmImportFormat, count);

    public static string DiskFree(double gigabytes) =>
        string.Format(CultureInfo.CurrentCulture, DiskFreeFormat, gigabytes);

    public static string DoctorSummary(int problems, int warnings) =>
        string.Format(CultureInfo.CurrentCulture, DoctorSummaryFormat, problems, warnings);

    public static string FolderMissing(string path) =>
        string.Format(CultureInfo.CurrentCulture, FolderMissingFormat, path);

    public static string FolderOpen(string path, string account) =>
        string.Format(CultureInfo.CurrentCulture, FolderOpenFormat, path, account);

    public static string InvalidFile(string path, string problem) =>
        string.Format(CultureInfo.CurrentCulture, InvalidFileFormat, path, problem);

    public static string SetupDone(string address) =>
        string.Format(CultureInfo.CurrentCulture, SetupDoneFormat, address);

    public static string StartupFileMissing(string path) =>
        string.Format(CultureInfo.CurrentCulture, StartupFileMissingFormat, path);

    public static string StartupFileValid(string path) =>
        string.Format(CultureInfo.CurrentCulture, StartupFileValidFormat, path);

    public static string StorageUsed(double used, double limit) =>
        string.Format(CultureInfo.CurrentCulture, StorageUsedFormat, used, limit);

    public static string BlockHoursDescription(int maximum) =>
        string.Format(CultureInfo.CurrentCulture, BlockHoursDescriptionFormat, maximum);

    public static string BlockNotFound(string address) =>
        string.Format(CultureInfo.CurrentCulture, BlockNotFoundFormat, address);

    public static string ThreatListNotFound(string name) =>
        string.Format(CultureInfo.CurrentCulture, ThreatListNotFoundFormat, name);

    public static string ThreatListNotUpdated(string reason) =>
        string.Format(CultureInfo.CurrentCulture, ThreatListNotUpdatedFormat, reason);

    public static string ThreatListUpdated(int entries) =>
        string.Format(CultureInfo.CurrentCulture, ThreatListUpdatedFormat, entries);

    public static string UnknownSchemaVersion(string path, int version) =>
        string.Format(CultureInfo.CurrentCulture, UnknownSchemaVersionFormat, path, version);

    public static string UserKept(string name) =>
        string.Format(CultureInfo.CurrentCulture, UserKeptFormat, name);

    public static string UserNameTaken(string name) =>
        string.Format(CultureInfo.CurrentCulture, UserNameTakenFormat, name);

    private static string Get([CallerMemberName] string name = "") =>
        Resources.GetString(name, CultureInfo.CurrentUICulture)
        ?? throw new MissingManifestResourceException($"There is no text named '{name}'.");
}
