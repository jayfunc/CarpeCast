import Foundation

private var stringTables: [String: [String: String]] = [:]

func getLocalizedString(_ key: String, language: String) -> String {
    let code = resolvedLanguageCode(for: language)
    if let table = stringTables[code] {
        return table[key] ?? key
    }

    let table: [String: String]
    if let path = Bundle.main.resourceURL?
        .appendingPathComponent("\(code).lproj")
        .appendingPathComponent("Localizable.strings"),
       let loaded = NSDictionary(contentsOfFile: path.path) as? [String: String] {
        table = loaded
    } else {
        table = [:]
    }
    stringTables[code] = table
    return table[key] ?? key
}

func resolvedLanguageCode(for setting: String) -> String {
    let tag = setting == "System"
        ? (Locale.preferredLanguages.first ?? Locale.current.identifier)
        : setting

    if tag.hasPrefix("zh") {
        if tag.contains("Hant") || tag.contains("TW") || tag.contains("HK") || tag.contains("MO") {
            return "zh-Hant"
        }
        return "zh-Hans"
    }
    if tag.hasPrefix("ja") {
        return "ja"
    }
    return "en"
}
