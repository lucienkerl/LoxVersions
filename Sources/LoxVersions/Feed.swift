import Foundation

/// Ein Eintrag aus dem Abschnitt <update type="configmac"> der updatecheck.xml.
struct FeedItem: Equatable {
    var level: Level
    var version: String
    var url: String
    var crc32: String?
    var size: Int64?
}

enum Feed {
    static let url = URL(string: "https://update.loxone.com/updatecheck.xml")!

    static func fetch() async throws -> [FeedItem] {
        let request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 30)
        let (data, response) = try await URLSession.shared.data(for: request)
        let code = (response as? HTTPURLResponse)?.statusCode ?? 0
        guard code == 200 else { throw AppError("Update-Feed antwortet mit HTTP \(code)") }
        return try parse(data)
    }

    static func parse(_ data: Data) throws -> [FeedItem] {
        let delegate = ConfigMacParser()
        let parser = XMLParser(data: data)
        parser.delegate = delegate
        guard parser.parse() else {
            throw AppError("Update-Feed nicht lesbar: \(parser.parserError?.localizedDescription ?? "unbekannter Fehler")")
        }
        // "Release" und "LatestRelease" können doppelt vorkommen
        var seen = Set<String>()
        return delegate.items.filter { seen.insert("\($0.level.rawValue)|\($0.version)").inserted }
    }
}

private final class ConfigMacParser: NSObject, XMLParserDelegate {
    var items: [FeedItem] = []
    private var inConfigMac = false

    func parser(_ parser: XMLParser, didStartElement name: String, namespaceURI: String?,
                qualifiedName: String?, attributes: [String: String]) {
        if name == "update" {
            inConfigMac = attributes["type"] == "configmac"
            return
        }
        guard inConfigMac, let level = Level(feedTag: name),
              let version = attributes["Version"], let path = attributes["Path"] else { return }
        items.append(FeedItem(level: level, version: version, url: path,
                              crc32: attributes["crc32"],
                              size: attributes["Filesize"].flatMap { Int64($0) }))
    }

    func parser(_ parser: XMLParser, didEndElement name: String, namespaceURI: String?, qualifiedName: String?) {
        if name == "update" { inConfigMac = false }
    }
}
