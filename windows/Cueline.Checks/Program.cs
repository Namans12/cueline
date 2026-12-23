using Cueline.Checks;

// The logic checks for Cueline.Core, in the order of mac/Sources/PresenterChecks/main.swift.
KeyChecks.Run();
SettingsChecks.Run();
FileChecks.Run();
DocxChecks.Run();
RtfChecks.Run();
BridgeChecks.Run();
GeometryChecks.Run();
PromptChecks.Run();
VoiceChecks.Run();
SpeechChecks.Run();
PanelChecks.Run();
LookChecks.Run();
PageChecks.Run();
WindowChecks.Run();
AskFlowChecks.Run();
AskSessionChecks.Run();
AskTextChecks.Run();
AskPresetChecks.Run();
AskModeChecks.Run();
RecapChecks.Run();
ScreenChecks.Run();
LiveChecks.Run();
ClaudeChecks.Run();
AssistantChecks.Run();
ChatChecks.Run();
ChatListChecks.Run();
AskControllerChecks.Run();
AskMoreChecks.Run();
PluginChecks.Run();

return Checks.Summary();
