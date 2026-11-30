import AppKit
import CoreGraphics
import SwiftUI

/// Procedural @2x Retina-ready (64x64 px in 32x32 pt) Frutiger Aero crystal-glass cursors
/// matching the Windows v3.2.2 Alchemy Desktop Aero Arrow and Aero Hand cursors.
/// Main-thread UI utility.
public final class AeroCursors {
    public static let shared = AeroCursors()

    public let arrow: NSCursor
    public let hand: NSCursor

    private var handHoverDepth: Int = 0
    private var isInsideWindow: Bool = false

    private init() {
        let arrowImg = AeroCursors.makeRetinaImage32 { ctx in
            AeroCursors.paintArrow128(ctx)
        }
        let handImg = AeroCursors.makeRetinaImage32 { ctx in
            AeroCursors.paintHand128(ctx)
        }

        // Hotspots are specified in points from the top-left corner of the 32x32 pt cursor.
        self.arrow = NSCursor(image: arrowImg, hotSpot: NSPoint(x: 3.0, y: 2.0))
        self.hand = NSCursor(image: handImg, hotSpot: NSPoint(x: 10.0, y: 3.0))
    }

    public func windowMouseEntered() {
        isInsideWindow = true
        handHoverDepth = 0
        arrow.set()
    }

    public func windowMouseExited() {
        isInsideWindow = false
        handHoverDepth = 0
        NSCursor.arrow.set()
    }

    public func setHandHover(_ hovering: Bool) {
        if hovering {
            handHoverDepth += 1
            hand.set()
        } else {
            handHoverDepth = max(0, handHoverDepth - 1)
            if handHoverDepth == 0 {
                if isInsideWindow {
                    arrow.set()
                } else {
                    NSCursor.arrow.set()
                }
            }
        }
    }

    public func applyCurrentCursor() {
        if handHoverDepth > 0 {
            hand.set()
        } else if isInsideWindow {
            arrow.set()
        } else {
            NSCursor.arrow.set()
        }
    }

    public func resetToSystemArrow() {
        isInsideWindow = false
        handHoverDepth = 0
        NSCursor.arrow.set()
    }

    private static func makeRetinaImage32(_ paint128: (CGContext) -> Void) -> NSImage {
        let pixelSize = 64
        guard let rep = NSBitmapImageRep(
            bitmapDataPlanes: nil,
            pixelsWide: pixelSize,
            pixelsHigh: pixelSize,
            bitsPerSample: 8,
            samplesPerPixel: 4,
            hasAlpha: true,
            isPlanar: false,
            colorSpaceName: .deviceRGB,
            bytesPerRow: 0,
            bitsPerPixel: 0
        ) else {
            return NSImage(size: NSSize(width: 32.0, height: 32.0))
        }

        rep.size = NSSize(width: 32.0, height: 32.0)

        if let nsCtx = NSGraphicsContext(bitmapImageRep: rep) {
            NSGraphicsContext.saveGraphicsState()
            NSGraphicsContext.current = nsCtx
            let ctx = nsCtx.cgContext
            ctx.setAllowsAntialiasing(true)
            ctx.setShouldAntialias(true)
            ctx.interpolationQuality = .high
            ctx.clear(CGRect(x: 0.0, y: 0.0, width: CGFloat(pixelSize), height: CGFloat(pixelSize)))

            // Map 128x128 top-left virtual space onto 64x64 @2x pixels (top-left origin).
            ctx.translateBy(x: 0.0, y: CGFloat(pixelSize))
            ctx.scaleBy(x: 0.5, y: -0.5)
            paint128(ctx)

            NSGraphicsContext.restoreGraphicsState()
        }

        let image = NSImage(size: NSSize(width: 32.0, height: 32.0))
        image.addRepresentation(rep)
        return image
    }

    private static func paintArrow128(_ ctx: CGContext) {
        let cs = CGColorSpaceCreateDeviceRGB()
        let path = CGMutablePath()
        // Hotspot at (12, 8) in 128x128 => (3, 2) pt in 32x32
        path.move(to: CGPoint(x: 12.0, y: 8.0))
        path.addLine(to: CGPoint(x: 12.0, y: 98.0))
        path.addLine(to: CGPoint(x: 35.0, y: 77.0))
        path.addLine(to: CGPoint(x: 51.0, y: 114.0))
        path.addLine(to: CGPoint(x: 67.0, y: 107.0))
        path.addLine(to: CGPoint(x: 51.0, y: 71.0))
        path.addLine(to: CGPoint(x: 84.0, y: 71.0))
        path.closeSubpath()

        // Outer translucent electric-cyan aura
        ctx.saveGState()
        ctx.setLineJoin(.round)
        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.28, 0.85, 1.0, 0.19])!)
        ctx.setLineWidth(14.0)
        ctx.strokePath()

        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.43, 0.91, 1.0, 0.30])!)
        ctx.setLineWidth(8.0)
        ctx.strokePath()
        ctx.restoreGState()

        // Translucent Frutiger Aero ice-aqua to sapphire crystal body
        ctx.saveGState()
        ctx.addPath(path)
        ctx.clip()

        let bodyColors: [CGColor] = [
            CGColor(colorSpace: cs, components: [0.83, 0.98, 1.0, 0.95])!,
            CGColor(colorSpace: cs, components: [0.18, 0.73, 1.0, 0.89])!,
            CGColor(colorSpace: cs, components: [0.05, 0.33, 0.71, 0.91])!
        ]
        let bodyLocations: [CGFloat] = [0.0, 0.45, 1.0]
        if let bodyGrad = CGGradient(colorsSpace: cs, colors: bodyColors as CFArray, locations: bodyLocations) {
            ctx.drawLinearGradient(
                bodyGrad,
                start: CGPoint(x: 10.0, y: 8.0),
                end: CGPoint(x: 76.0, y: 114.0),
                options: [.drawsBeforeStartLocation, .drawsAfterEndLocation]
            )
        }

        // Sharp upper-left diagonal glass facet specular sheen
        let facet = CGMutablePath()
        facet.move(to: CGPoint(x: 12.0, y: 8.0))
        facet.addLine(to: CGPoint(x: 12.0, y: 86.0))
        facet.addLine(to: CGPoint(x: 40.0, y: 52.0))
        facet.addLine(to: CGPoint(x: 78.0, y: 66.0))
        facet.closeSubpath()

        ctx.saveGState()
        ctx.addPath(facet)
        ctx.clip()
        let specColors: [CGColor] = [
            CGColor(colorSpace: cs, components: [1.0, 1.0, 1.0, 0.86])!,
            CGColor(colorSpace: cs, components: [1.0, 1.0, 1.0, 0.07])!
        ]
        if let specGrad = CGGradient(colorsSpace: cs, colors: specColors as CFArray, locations: [0.0, 1.0]) {
            ctx.drawLinearGradient(
                specGrad,
                start: CGPoint(x: 12.0, y: 8.0),
                end: CGPoint(x: 64.0, y: 68.0),
                options: [.drawsBeforeStartLocation, .drawsAfterEndLocation]
            )
        }
        ctx.restoreGState()

        // Lower aqua caustic internal bounce glow
        let bounceColors: [CGColor] = [
            CGColor(colorSpace: cs, components: [0.47, 0.96, 1.0, 0.0])!,
            CGColor(colorSpace: cs, components: [0.51, 0.97, 1.0, 0.53])!
        ]
        if let bounceGrad = CGGradient(colorsSpace: cs, colors: bounceColors as CFArray, locations: [0.0, 1.0]) {
            ctx.drawLinearGradient(
                bounceGrad,
                start: CGPoint(x: 45.0, y: 60.0),
                end: CGPoint(x: 45.0, y: 116.0),
                options: []
            )
        }
        ctx.restoreGState()

        // Crisp dark-sapphire outer contour + bright ice-white inner rim
        ctx.saveGState()
        ctx.setLineJoin(.round)
        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.03, 0.12, 0.27, 0.88])!)
        ctx.setLineWidth(6.2)
        ctx.strokePath()

        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.88, 0.99, 1.0, 0.97])!)
        ctx.setLineWidth(3.0)
        ctx.strokePath()
        ctx.restoreGState()
    }

    private static func addTopDome(to path: CGMutablePath, leftX: CGFloat, rightX: CGFloat, baseY: CGFloat, peakY: CGFloat) {
        let midX = (leftX + rightX) * 0.5
        let rx = (rightX - leftX) * 0.5
        let ry = baseY - peakY
        let kx = rx * 0.55228475
        let ky = ry * 0.55228475

        path.addCurve(
            to: CGPoint(x: midX, y: peakY),
            control1: CGPoint(x: leftX, y: baseY - ky),
            control2: CGPoint(x: midX - kx, y: peakY)
        )
        path.addCurve(
            to: CGPoint(x: rightX, y: baseY),
            control1: CGPoint(x: midX + kx, y: peakY),
            control2: CGPoint(x: rightX, y: baseY - ky)
        )
    }

    private static func paintHand128(_ ctx: CGContext) {
        let cs = CGColorSpaceCreateDeviceRGB()
        let path = CGMutablePath()

        // Hotspot at (40, 12) in 128x128 => (10, 3) pt in 32x32 (index fingertip)
        path.move(to: CGPoint(x: 31.0, y: 19.0))
        addTopDome(to: path, leftX: 31.0, rightX: 49.0, baseY: 19.0, peakY: 10.0)
        path.addLine(to: CGPoint(x: 49.0, y: 46.0))
        // Middle finger dome
        addTopDome(to: path, leftX: 49.0, rightX: 66.0, baseY: 46.0, peakY: 38.0)
        path.addLine(to: CGPoint(x: 66.0, y: 50.0))
        // Ring finger dome
        addTopDome(to: path, leftX: 66.0, rightX: 82.0, baseY: 50.0, peakY: 42.0)
        path.addLine(to: CGPoint(x: 82.0, y: 56.0))
        // Pinky finger dome
        addTopDome(to: path, leftX: 82.0, rightX: 97.0, baseY: 56.0, peakY: 48.0)
        // Right palm curving cleanly into wrist cuff
        path.addCurve(
            to: CGPoint(x: 80.0, y: 114.0),
            control1: CGPoint(x: 99.0, y: 82.0),
            control2: CGPoint(x: 91.0, y: 102.0)
        )
        path.addLine(to: CGPoint(x: 42.0, y: 114.0))
        // Left wrist curving up into thumb
        path.addCurve(
            to: CGPoint(x: 13.0, y: 74.0),
            control1: CGPoint(x: 33.0, y: 100.0),
            control2: CGPoint(x: 23.0, y: 90.0)
        )
        // Rounded thumb tip curving into index web
        path.addCurve(
            to: CGPoint(x: 23.0, y: 58.0),
            control1: CGPoint(x: 9.0, y: 65.0),
            control2: CGPoint(x: 15.0, y: 56.0)
        )
        path.addLine(to: CGPoint(x: 31.0, y: 65.0))
        path.addLine(to: CGPoint(x: 31.0, y: 19.0))
        path.closeSubpath()

        // Outer translucent electric-cyan aura
        ctx.saveGState()
        ctx.setLineJoin(.round)
        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.28, 0.85, 1.0, 0.19])!)
        ctx.setLineWidth(14.0)
        ctx.strokePath()

        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.43, 0.91, 1.0, 0.30])!)
        ctx.setLineWidth(8.0)
        ctx.strokePath()
        ctx.restoreGState()

        // Translucent Frutiger Aero crystal-aqua body
        ctx.saveGState()
        ctx.addPath(path)
        ctx.clip()

        let bodyColors: [CGColor] = [
            CGColor(colorSpace: cs, components: [0.83, 0.98, 1.0, 0.95])!,
            CGColor(colorSpace: cs, components: [0.18, 0.75, 1.0, 0.90])!,
            CGColor(colorSpace: cs, components: [0.05, 0.33, 0.71, 0.91])!
        ]
        if let bodyGrad = CGGradient(colorsSpace: cs, colors: bodyColors as CFArray, locations: [0.0, 0.48, 1.0]) {
            ctx.drawLinearGradient(
                bodyGrad,
                start: CGPoint(x: 14.0, y: 10.0),
                end: CGPoint(x: 92.0, y: 116.0),
                options: [.drawsBeforeStartLocation, .drawsAfterEndLocation]
            )
        }

        // Upper elliptical glass gloss sheen
        ctx.saveGState()
        ctx.addEllipse(in: CGRect(x: 16.0, y: 6.0, width: 74.0, height: 66.0))
        ctx.clip()
        let specColors: [CGColor] = [
            CGColor(colorSpace: cs, components: [1.0, 1.0, 1.0, 0.84])!,
            CGColor(colorSpace: cs, components: [1.0, 1.0, 1.0, 0.05])!
        ]
        if let specGrad = CGGradient(colorsSpace: cs, colors: specColors as CFArray, locations: [0.0, 1.0]) {
            ctx.drawLinearGradient(
                specGrad,
                start: CGPoint(x: 50.0, y: 10.0),
                end: CGPoint(x: 50.0, y: 68.0),
                options: [.drawsBeforeStartLocation, .drawsAfterEndLocation]
            )
        }
        ctx.restoreGState()

        // Lower aqua bounce glow
        let bounceColors: [CGColor] = [
            CGColor(colorSpace: cs, components: [0.47, 0.96, 1.0, 0.0])!,
            CGColor(colorSpace: cs, components: [0.51, 0.97, 1.0, 0.53])!
        ]
        if let bounceGrad = CGGradient(colorsSpace: cs, colors: bounceColors as CFArray, locations: [0.0, 1.0]) {
            ctx.drawLinearGradient(
                bounceGrad,
                start: CGPoint(x: 60.0, y: 76.0),
                end: CGPoint(x: 60.0, y: 116.0),
                options: []
            )
        }

        // Subtle etched glass finger crease lines for crisp readability
        ctx.setLineCap(.round)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.04, 0.19, 0.41, 0.62])!)
        ctx.setLineWidth(3.4)
        ctx.move(to: CGPoint(x: 49.0, y: 46.0))
        ctx.addLine(to: CGPoint(x: 49.0, y: 68.0))
        ctx.move(to: CGPoint(x: 66.0, y: 50.0))
        ctx.addLine(to: CGPoint(x: 66.0, y: 71.0))
        ctx.move(to: CGPoint(x: 82.0, y: 56.0))
        ctx.addLine(to: CGPoint(x: 82.0, y: 74.0))
        ctx.strokePath()
        ctx.restoreGState()

        // Crisp dark-sapphire outer contour + bright ice-white inner highlight
        ctx.saveGState()
        ctx.setLineJoin(.round)
        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.03, 0.12, 0.27, 0.88])!)
        ctx.setLineWidth(6.2)
        ctx.strokePath()

        ctx.addPath(path)
        ctx.setStrokeColor(CGColor(colorSpace: cs, components: [0.88, 0.99, 1.0, 0.97])!)
        ctx.setLineWidth(3.0)
        ctx.strokePath()
        ctx.restoreGState()
    }
}

/// NSHostingView subclass that owns cursor rects and enter/exit tracking for the settings window.
public final class AeroCursorHostingView<Content: View>: NSHostingView<Content> {
    private var trackingAreaRef: NSTrackingArea?

    public override func updateTrackingAreas() {
        super.updateTrackingAreas()
        if let existing = trackingAreaRef {
            removeTrackingArea(existing)
        }
        let area = NSTrackingArea(
            rect: bounds,
            options: [.mouseEnteredAndExited, .cursorUpdate, .activeAlways, .inVisibleRect],
            owner: self,
            userInfo: nil
        )
        addTrackingArea(area)
        trackingAreaRef = area
    }

    public override func resetCursorRects() {
        super.resetCursorRects()
        discardCursorRects()
        addCursorRect(bounds, cursor: AeroCursors.shared.arrow)
    }

    public override func mouseEntered(with event: NSEvent) {
        super.mouseEntered(with: event)
        AeroCursors.shared.windowMouseEntered()
    }

    public override func mouseExited(with event: NSEvent) {
        super.mouseExited(with: event)
        AeroCursors.shared.windowMouseExited()
    }

    public override func cursorUpdate(with event: NSEvent) {
        AeroCursors.shared.applyCurrentCursor()
    }
}

/// SwiftUI ViewModifier applying the Frutiger Aero crystal Hand cursor on hover.
@available(macOS 13.0, *)
public struct AeroHandCursorModifier: ViewModifier {
    @State private var hovering: Bool = false

    public func body(content: Content) -> some View {
        content
            .onHover { isOver in
                guard isOver != hovering else { return }
                hovering = isOver
                AeroCursors.shared.setHandHover(isOver)
            }
            .onDisappear {
                if hovering {
                    hovering = false
                    AeroCursors.shared.setHandHover(false)
                }
            }
    }
}

@available(macOS 13.0, *)
public extension View {
    func aeroHandCursor() -> some View {
        modifier(AeroHandCursorModifier())
    }
}
