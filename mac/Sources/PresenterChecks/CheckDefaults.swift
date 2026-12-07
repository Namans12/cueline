import Foundation

/// The one UserDefaults suite the settings checks use. A suite named by an absolute path is stored at that path, so
/// the checks write to the temporary folder and never leave files in ~/Library/Preferences (a plain suite name
/// leaves an empty plist there even after its domain is removed). Each check clears it when done, and
/// `removeCheckSuiteFile()` deletes the file at the end of the run.
let checkSuite = FileManager.default.temporaryDirectory.appendingPathComponent("cueline.checks").path

func removeCheckSuiteFile() {
    UserDefaults.standard.removePersistentDomain(forName: checkSuite)
    try? FileManager.default.removeItem(atPath: checkSuite + ".plist")
}
