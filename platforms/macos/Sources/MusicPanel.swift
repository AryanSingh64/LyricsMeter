import Foundation
import SwiftUI
import AppKit

private struct Track: Equatable {
    let artist: String
    let title: String
}

private struct Playback {
    let track: Track
    let position: Double
    let playing: Bool
    let player: String
}

private struct SongLyrics {
    var timed: [(Double, String)] = []
    var plain = ""

    init(_ synced: String = "", _ plainText: String = "") {
        plain = plainText
        let regex = Self.stamp
        for row in synced.components(separatedBy: .newlines) {
            let source = row as NSString
            let range = NSRange(location: 0, length: source.length)
            let text = regex.stringByReplacingMatches(in: row, range: range, withTemplate: "")
                .trimmingCharacters(in: .whitespaces)
            for match in regex.matches(in: row, range: range) {
                if let minutes = Double(source.substring(with: match.range(at: 1))),
                   let seconds = Double(source.substring(with: match.range(at: 2))) {
                    timed.append((minutes * 60 + seconds, text))
                }
            }
        }
        timed.sort { $0.0 < $1.0 }
        if plain.isEmpty { plain = timed.map { $0.1 }.joined(separator: "\n") }
    }

    private static let stamp = try! NSRegularExpression(pattern: #"\[(\d+):(\d{2}(?:\.\d+)?)\]"#)

    static func load(_ track: Track) async -> SongLyrics {
        struct Record: Decodable {
            let artistName, trackName: String
            let syncedLyrics, plainLyrics: String?
        }
        func fetch(_ url: URL) async throws -> Data {
            var request = URLRequest(url: url, timeoutInterval: 7)
            request.setValue("LyricsMeter/0.1", forHTTPHeaderField: "User-Agent")
            let (data, response) = try await URLSession.shared.data(for: request)
            guard (response as? HTTPURLResponse)?.statusCode == 200 else { throw URLError(.badServerResponse) }
            return data
        }
        var parts = URLComponents(string: "https://lrclib.net/api/search")!
        parts.queryItems = [URLQueryItem(name: "artist_name", value: track.artist),
                            URLQueryItem(name: "track_name", value: track.title)]
        var fallback = SongLyrics()
        if let url = parts.url, let data = try? await fetch(url),
           let records = try? JSONDecoder().decode([Record].self, from: data) {
            for record in records where record.trackName.caseInsensitiveCompare(track.title) == .orderedSame &&
                record.artistName.caseInsensitiveCompare(track.artist) == .orderedSame {
                let result = SongLyrics(record.syncedLyrics ?? "", record.plainLyrics ?? "")
                if !result.timed.isEmpty { return result }
                if fallback.plain.isEmpty { fallback = result }
            }
        }
        if !Task.isCancelled && fallback.plain.isEmpty && !track.artist.isEmpty {
            let allowed = CharacterSet.alphanumerics
            if let artist = track.artist.addingPercentEncoding(withAllowedCharacters: allowed),
               let title = track.title.addingPercentEncoding(withAllowedCharacters: allowed),
               let url = URL(string: "https://api.lyrics.ovh/v1/\(artist)/\(title)"),
               let data = try? await fetch(url),
               let response = try? JSONDecoder().decode([String: String].self, from: data) {
                fallback = SongLyrics("", response["lyrics"] ?? "")
            }
        }
        return fallback
    }
}

private final class MacPlayer {
    private var scripts: [String: NSAppleScript] = [:]
    var accessDenied = false
    private let players = [("com.apple.Music", "Music"), ("com.spotify.client", "Spotify")]

    private func run(_ player: String, _ command: String) -> NSAppleEventDescriptor? {
        let source = "with timeout of 2 seconds\n tell application \"\(player)\"\n \(command)\n end tell\nend timeout"
        if scripts[source] == nil { scripts[source] = NSAppleScript(source: source) }
        var error: NSDictionary?
        let result = scripts[source]?.executeAndReturnError(&error)
        if let error = error {
            if error["NSAppleScriptErrorNumber"] as? Int == -1743 { accessDenied = true }
            return nil
        }
        return result
    }

    func sample() -> Playback? {
        var paused: Playback?
        accessDenied = false
        for (bundle, player) in players where !NSRunningApplication.runningApplications(withBundleIdentifier: bundle).isEmpty {
            let query = "if player state is stopped then return {}\nreturn {artist of current track, name of current track, player position, player state is playing}"
            guard let data = run(player, query), data.numberOfItems == 4,
                  let title = data.atIndex(2)?.stringValue, !title.isEmpty else { continue }
            let artist = data.atIndex(1)?.stringValue ?? ""
            let position = data.atIndex(3)?.doubleValue ?? 0
            let result = Playback(track: Track(artist: artist, title: title), position: position,
                                  playing: data.atIndex(4)?.booleanValue ?? false, player: player)
            if result.playing { return result }
            if paused == nil { paused = result }
        }
        return paused
    }

    func control(_ player: String, _ command: String) {
        guard let item = players.first(where: { $0.1 == player }),
              !NSRunningApplication.runningApplications(withBundleIdentifier: item.0).isEmpty else { return }
        _ = run(player, command)
    }
}

struct MusicPanel: View {
    @State private var current: Playback?
    @State private var lyrics = SongLyrics()
    @State private var loaded: Track?
    @State private var fullText = false
    @Environment(\.scenePhase) private var phase
    @State private var mac = MacPlayer()
    @State private var denied = false

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if let item = current {
                Text(item.track.title).font(.headline)
                if !item.track.artist.isEmpty { Text(item.track.artist).font(.subheadline) }
                if loaded == item.track {
                    let line = lyrics.timed.last { $0.0 <= item.position }?.1 ?? ""
                    if fullText || lyrics.timed.isEmpty {
                        ScrollView { Text(lyrics.plain.isEmpty ? "Lyrics unavailable" : lyrics.plain)
                                .frame(maxWidth: .infinity, alignment: .leading).textSelection(.enabled) }
                            .frame(maxHeight: 130)
                    } else { Text(line.isEmpty ? "♪" : line) }
                    if !lyrics.timed.isEmpty {
                        Button(fullText ? "Follow playback" : "Full lyrics") { fullText.toggle() }
                    }
                } else { Text("Finding lyrics…") }
                HStack {
                    Button("Previous") { control(0, item) }
                    Button(item.playing ? "Pause" : "Play") { control(1, item) }
                    Button("Next") { control(2, item) }
                }.buttonStyle(.bordered)
            } else {
                Text(denied ? "Allow LyricsMeter to control the player in Automation settings." : "Play a song in Music or Spotify to see lyrics.")
            }
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .task(id: phase) {
            while !Task.isCancelled {
                refresh()
                do { try await Task.sleep(nanoseconds: 750_000_000) } catch { break }
            }
        }
        .task(id: current?.track) {
            loaded = nil
            lyrics = SongLyrics()
            fullText = false
            if let track = current?.track {
                let result = await SongLyrics.load(track)
                if !Task.isCancelled && current?.track == track { lyrics = result; loaded = track }
            }
        }
    }

    private func refresh() {
        current = mac.sample()
        denied = mac.accessDenied
    }

    private func control(_ action: Int, _ item: Playback) {
        mac.control(item.player, ["previous track", "playpause", "next track"][action])
        refresh()
    }
}
