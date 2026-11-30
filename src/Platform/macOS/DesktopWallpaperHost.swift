import AppKit
import CoreGraphics
import Foundation
import MetalKit

/// Manages one borderless click-through desktop NSWindow per connected NSScreen
/// (strictly above static macOS wallpaper and below Finder icons & Desktop Widgets),
/// plus an optional resizable pop-out preview window and fullscreen-app auto-pause.
final class DesktopWallpaperHost: NSObject, NSWindowDelegate {
    private let metalEngine: MacMetalEngine?
    private var desktopWindows: [NSWindow] = []
    private var desktopViews: [MetalWallpaperView] = []

    private var previewWindow: NSWindow?
    private var previewView: MetalWallpaperView?

    private(set) var primaryPixelWidth: Int = 1920
    private(set) var primaryPixelHeight: Int = 1080
    private(set) var monitorRefreshHz: Int = 60
    private(set) var isAttached: Bool = false

    var onScreensChanged: (() -> Void)?

    init(metalEngine: MacMetalEngine?) {
        self.metalEngine = metalEngine
        super.init()
        NotificationCenter.default.addObserver(
            self,
            selector: #selector(handleScreenParametersChanged(_:)),
            name: NSApplication.didChangeScreenParametersNotification,
            object: nil
        )
        refreshScreenMetrics()
    }

    deinit {
        NotificationCenter.default.removeObserver(self)
        detachDesktop()
        closePreviewWindow()
    }

    func attachToDesktop() {
        detachDesktop()
        refreshScreenMetrics()

        guard let engine = metalEngine else {
            isAttached = false
            return
        }

        let desktopLevel = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopWindow)) + 1)

        for screen in NSScreen.screens {
            let frame = screen.frame
            let win = NSWindow(
                contentRect: frame,
                styleMask: [.borderless],
                backing: .buffered,
                defer: false
            )
            win.setFrame(frame, display: false)
            win.level = desktopLevel
            win.isOpaque = true
            win.backgroundColor = .black
            win.hasShadow = false
            win.ignoresMouseEvents = true
            win.isReleasedWhenClosed = false
            win.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]

            let mtkView = MetalWallpaperView(
                frame: NSRect(origin: .zero, size: frame.size),
                engine: engine
            )
            mtkView.autoresizingMask = [.width, .height]
            win.contentView = mtkView
            win.orderFrontRegardless()

            desktopWindows.append(win)
            desktopViews.append(mtkView)
        }

        isAttached = !desktopWindows.isEmpty
    }

    func detachDesktop() {
        for win in desktopWindows {
            win.orderOut(nil)
            win.contentView = nil
            win.close()
        }
        desktopWindows.removeAll()
        desktopViews.removeAll()
        isAttached = false
    }

    func presentAllViews() {
        for view in desktopViews {
            view.draw()
        }
        if let pv = previewView, let pw = previewWindow, pw.isVisible {
            pv.draw()
        }
    }

    func togglePreviewWindow() {
        if let pw = previewWindow, pw.isVisible {
            closePreviewWindow()
            return
        }
        guard let engine = metalEngine else { return }

        let rect = NSRect(x: 0, y: 0, width: 960, height: 540)
        let win = NSWindow(
            contentRect: rect,
            styleMask: [.titled, .closable, .miniaturizable, .resizable],
            backing: .buffered,
            defer: false
        )
        win.title = "Alchemy Desktop — Preview"
        win.minSize = NSSize(width: 320, height: 180)
        win.backgroundColor = .black
        win.isReleasedWhenClosed = false
        win.delegate = self

        let view = MetalWallpaperView(frame: rect, engine: engine)
        view.autoresizingMask = [.width, .height]
        win.contentView = view
        win.center()
        win.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)

        previewWindow = win
        previewView = view
    }

    func closePreviewWindow() {
        if let pw = previewWindow {
            pw.delegate = nil
            pw.orderOut(nil)
            pw.contentView = nil
            pw.close()
        }
        previewWindow = nil
        previewView = nil
    }

    func windowWillClose(_ notification: Notification) {
        if let win = notification.object as? NSWindow, win === previewWindow {
            previewWindow = nil
            previewView = nil
        }
    }

    /// Checks whether another app has a fullscreen window covering the primary display.
    func isAnotherAppFullscreen() -> Bool {
        guard let frontApp = NSWorkspace.shared.frontmostApplication else { return false }
        let myPid = ProcessInfo.processInfo.processIdentifier
        let frontPid = frontApp.processIdentifier
        if frontPid == myPid { return false }

        if let bid = frontApp.bundleIdentifier {
            if bid == "com.apple.finder" || bid == "com.apple.dock" || bid == "com.apple.systemuiserver" {
                return false
            }
        }

        guard let primary = NSScreen.screens.first else { return false }
        let primaryW = primary.frame.width
        let primaryH = primary.frame.height
        guard primaryW > 100, primaryH > 100 else { return false }

        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else {
            return false
        }

        for info in list {
            guard let ownerPid = info[kCGWindowOwnerPID as String] as? Int32, ownerPid == frontPid else { continue }
            guard let layer = info[kCGWindowLayer as String] as? Int, layer == 0 else { continue }
            guard let boundsDict = info[kCGWindowBounds as String] as? NSDictionary else { continue }
            var rect = CGRect.zero
            guard CGRectMakeWithDictionaryRepresentation(boundsDict as CFDictionary, &rect) else { continue }

            // Match fullscreen covering the primary display (origin near (0,0) in CG display coords)
            if rect.origin.x <= 2.0 && rect.origin.y <= 2.0 &&
                rect.width >= primaryW - 2.0 && rect.height >= primaryH - 2.0 {
                return true
            }
        }
        return false
    }

    private func refreshScreenMetrics() {
        let screens = NSScreen.screens
        var maxHz = 60
        for s in screens {
            let hz = s.maximumFramesPerSecond
            if hz > maxHz { maxHz = hz }
        }
        monitorRefreshHz = max(30, maxHz)

        if let primary = screens.first {
            let scale = primary.backingScaleFactor
            // Cap internal baseline to 2560x1440-equivalent so 5K Retina renders super smoothly
            let rawW = Int((primary.frame.width * scale).rounded())
            let rawH = Int((primary.frame.height * scale).rounded())
            if rawW > 2560 || rawH > 1440 {
                let ratio = min(2560.0 / Double(rawW), 1440.0 / Double(rawH))
                primaryPixelWidth = max(640, Int((Double(rawW) * ratio).rounded())) & ~1
                primaryPixelHeight = max(360, Int((Double(rawH) * ratio).rounded())) & ~1
            } else {
                primaryPixelWidth = max(640, rawW) & ~1
                primaryPixelHeight = max(360, rawH) & ~1
            }
        }
    }

    @objc private func handleScreenParametersChanged(_ note: Notification) {
        if isAttached {
            attachToDesktop()
        } else {
            refreshScreenMetrics()
        }
        onScreensChanged?()
    }
}
