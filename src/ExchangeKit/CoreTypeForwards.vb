Option Strict On

Imports System.Runtime.CompilerServices

' FMSWIN-1354: forward all 101 public top-level types moved into Sza.ExchangeKit.Core so
' Sza.ExchangeKit preserves exact CLR type identity and binary compatibility for existing consumers.

' ConnectionDiagnosisEngine.vb
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisTarget))>
<Assembly: TypeForwardedTo(GetType(ProbeOutcome))>
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisContext))>
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisResult))>
<Assembly: TypeForwardedTo(GetType(IConnectionDiagnosisProbeProvider))>
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisEngine))>
<Assembly: TypeForwardedTo(GetType(DefaultConnectionDiagnosisProbeProvider))>

' ConnectionDiagnosisLocalization.vb
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisLocalization))>

' ConnectionDiagnosisMessage.vb
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisKind))>
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisMessage))>
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisMessages))>

' ConnectionDiagnosisStep.vb
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisStep))>
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisApplies))>
<Assembly: TypeForwardedTo(GetType(ConnectionDiagnosisStepInfo))>

' OutsideVisibilityChecker.vb
<Assembly: TypeForwardedTo(GetType(OutsideVisibilityVerdict))>
<Assembly: TypeForwardedTo(GetType(OutsideVisibilityResult))>
<Assembly: TypeForwardedTo(GetType(IOutsideVisibilityProbe))>
<Assembly: TypeForwardedTo(GetType(OutsideVisibilityChecker))>
<Assembly: TypeForwardedTo(GetType(DefaultOutsideVisibilityProbe))>

' RemoteControlAnswer.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlAnswer))>

' RemoteControlController.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlTransportKind))>
<Assembly: TypeForwardedTo(GetType(RemoteControlTargetFact))>
<Assembly: TypeForwardedTo(GetType(RemoteControlTargetDevice))>
<Assembly: TypeForwardedTo(GetType(RemoteControlControllerDevices))>
<Assembly: TypeForwardedTo(GetType(RemoteControlWaits))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRefusalRow))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRefusalRows))>
<Assembly: TypeForwardedTo(GetType(RemoteControlTimeoutAnswer))>
<Assembly: TypeForwardedTo(GetType(RemoteControlSentCommand))>
<Assembly: TypeForwardedTo(GetType(RemoteControlOfferedArg))>
<Assembly: TypeForwardedTo(GetType(RemoteControlOfferedVerb))>
<Assembly: TypeForwardedTo(GetType(RemoteControlOfferedManifest))>
<Assembly: TypeForwardedTo(GetType(RemoteControlCommandsCache))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRequestJson))>
<Assembly: TypeForwardedTo(GetType(RemoteControlCarrierReply))>
<Assembly: TypeForwardedTo(GetType(IRemoteCommandCarrier))>
<Assembly: TypeForwardedTo(GetType(RemoteControlAsk))>
<Assembly: TypeForwardedTo(GetType(RemoteControlSendOutcome))>
<Assembly: TypeForwardedTo(GetType(RemoteControlController))>

' RemoteControlGrants.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlVerbInfo))>
<Assembly: TypeForwardedTo(GetType(IRemoteControlVerbCatalogue))>
<Assembly: TypeForwardedTo(GetType(RemoteControlVerbCatalogue))>
<Assembly: TypeForwardedTo(GetType(RemoteControlDirectoryDevice))>
<Assembly: TypeForwardedTo(GetType(RemoteControlGrant))>
<Assembly: TypeForwardedTo(GetType(RemoteControlSettings))>
<Assembly: TypeForwardedTo(GetType(RemoteControlSettingsJson))>
<Assembly: TypeForwardedTo(GetType(IRemoteControlStore))>
<Assembly: TypeForwardedTo(GetType(MemoryRemoteControlStore))>

' RemoteControlJudge.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlControllerRef))>
<Assembly: TypeForwardedTo(GetType(RemoteControlInbound))>
<Assembly: TypeForwardedTo(GetType(RemoteControlDecisionKind))>
<Assembly: TypeForwardedTo(GetType(RemoteControlDecision))>
<Assembly: TypeForwardedTo(GetType(RemoteControlJudge))>

' RemoteControlLog.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlLogEntry))>
<Assembly: TypeForwardedTo(GetType(IRemoteControlLogSink))>
<Assembly: TypeForwardedTo(GetType(MemoryRemoteControlLogSink))>
<Assembly: TypeForwardedTo(GetType(RemoteControlLogWriter))>

' RemoteControlPower.vb
<Assembly: TypeForwardedTo(GetType(RemotePowerCountdown))>
<Assembly: TypeForwardedTo(GetType(RemotePowerCancelReason))>
<Assembly: TypeForwardedTo(GetType(RemotePowerPending))>

' RemoteControlRequest.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlArg))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRequest))>
<Assembly: TypeForwardedTo(GetType(RemoteControlParseOutcome))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRequestParser))>

' RemoteControlRing.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlRingState))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRingEntry))>
<Assembly: TypeForwardedTo(GetType(IRemoteControlRingReader))>
<Assembly: TypeForwardedTo(GetType(IRemoteControlRingStorage))>
<Assembly: TypeForwardedTo(GetType(MemoryRemoteControlRingStorage))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRingBegin))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRing))>

' RemoteControlVocabulary.vb
<Assembly: TypeForwardedTo(GetType(RemoteControlLimits))>
<Assembly: TypeForwardedTo(GetType(RemoteControlAccessMode))>
<Assembly: TypeForwardedTo(GetType(RemoteControlAccessModes))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRisk))>
<Assembly: TypeForwardedTo(GetType(RemoteControlConsent))>
<Assembly: TypeForwardedTo(GetType(RemoteControlGrantLevel))>
<Assembly: TypeForwardedTo(GetType(RemoteControlConfirm))>
<Assembly: TypeForwardedTo(GetType(RemoteControlGrantLevels))>
<Assembly: TypeForwardedTo(GetType(RemoteControlBaseVerbs))>
<Assembly: TypeForwardedTo(GetType(RemoteControlStatus))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRisks))>
<Assembly: TypeForwardedTo(GetType(RemoteControlStatuses))>
<Assembly: TypeForwardedTo(GetType(RemoteControlRefusal))>
<Assembly: TypeForwardedTo(GetType(RemoteControlTime))>

' ExchangeKitDrive.vb
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveStore))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveFailure))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveException))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveDeviceRecord))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveDevice))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveDevices))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveProgress))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveSendOutcome))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveSendResult))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDrivePacketFile))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDrivePacket))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveReceiveOutcome))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveReceiveResult))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveManifestSkip))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveManifest))>
<Assembly: TypeForwardedTo(GetType(ExchangeKitDriveChannel))>
