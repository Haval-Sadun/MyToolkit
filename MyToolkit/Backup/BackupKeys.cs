namespace MyToolkit.Backup;

/// <summary>The resource keys the backup feature reads from the app's strings (<c>UseBackup</c> checks them at startup). The report's row labels are the app's own keys, named by its <see cref="BackupMergeRow"/>s.</summary>
public static class BackupKeys
{
    public const string Prefix = "Toolkit_Backup_";

    private static readonly string[] Names =
    [
        "AddFailed", "AddedNothing", "AddedTitle", "BeamAddress", "BeamAddressBad", "BeamAddressPlaceholder", "BeamCodeDigits", "BeamCodePlaceholder", "BeamConnect", "BeamDamaged", "BeamFillCode", "BeamHowTo",
        "BeamNoWifi", "BeamNotACode", "BeamNotFound", "BeamOrType", "BeamReceiveBody", "BeamScanFailed", "BeamSearching", "BeamSending", "BeamSent", "BeamStop", "BeamTimedOut", "BeamTooMany", "BeamWaiting", "BeamWrongCode",
        "CantAdd", "CantRestore", "Choose", "LinkBad", "LinkBody", "LinkDownloading", "LinkFailed", "LinkFill", "LinkImport", "LinkPlaceholder",
        "ModeAdd", "ModeAddDetail", "ModeReplace", "ModeReplaceDetail", "ModeTitle", "PreviousAction", "PreviousBody", "PreviousTitle", "ReplaceAction", "ReplaceBody",
        "Report_Intro", "Report_Restart", "RestartNeeded", "RestartNeededTitle", "RestoreFailed", "RestoreTitle", "Saved",
        "SectionFile", "SectionFileHint", "SectionLink", "SectionLinkHint", "SectionWifi", "SectionWifiHint", "ShareTitle",
        "Section", "SectionHint", "ActionFailed",
        "Row_Backup", "Row_BackupHint", "Row_BeamReceive", "Row_BeamReceiveHint", "Row_BeamSend", "Row_BeamSendHint", "Row_ImportLink", "Row_ImportLinkHint",
        "Row_Restore", "Row_RestoreHint", "Row_RestorePrevious", "Row_RestorePreviousHint", "Row_ShareBackup", "Row_ShareBackupHint",
        "Err_Damaged", "Err_Format", "Err_Mismatch", "Err_Newer", "Err_NoDatabase", "Err_NotBackup", "Err_Old", "Err_TooLarge",
    ];

    /// <summary>Every key, in full, plus the two shared buttons the flow uses.</summary>
    public static IReadOnlyList<string> Required { get; } = Names.Select(name => Prefix + name).Concat(["Common_Done", "Common_Cancel"]).ToArray();
}
