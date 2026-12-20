import XCTest
@testable import Wren

final class CanvasEditorTests: XCTestCase {
    func testGoogleEditorsTurnOffWebKitMagnification() {
        for address in ["https://docs.google.com/document/d/abc/edit",
                        "https://docs.google.com/spreadsheets/d/abc/edit",
                        "https://docs.google.com/presentation/d/abc/edit"] {
            XCTAssertTrue(WebViewController.isCanvasEditor(URL(string: address)), address)
        }
    }

    func testOtherPagesKeepMagnification() {
        for address in ["https://example.com/document", "https://docs.google.com/", "https://www.google.com/search?q=docs"] {
            XCTAssertFalse(WebViewController.isCanvasEditor(URL(string: address)), address)
        }
        XCTAssertFalse(WebViewController.isCanvasEditor(nil))
    }
}
