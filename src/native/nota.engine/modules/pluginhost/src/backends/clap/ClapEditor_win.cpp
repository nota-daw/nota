// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

#include "backends/clap/ClapEditor.h"
#include "nota/core/Utf8Path.h"

#include <clap/clap.h>

#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

#include <cstdint>
#include <memory>
#include <string>

namespace nota::pluginhost::detail::clap {
namespace {

class Win32Window final : public ClapWindow {
  public:
    ~Win32Window() override {
        if (handle_) DestroyWindow(handle_);
    }

    bool create(const std::string& title, uint32_t width, uint32_t height, clap_window_t& parent) override {
        // Keep the child alive until the plug-in has acknowledged hide/destroy.
        WNDCLASSW cls{};
        cls.lpfnWndProc = windowProc;
        cls.hInstance = GetModuleHandleW(nullptr);
        cls.hCursor = LoadCursorW(nullptr, MAKEINTRESOURCEW(32512));
        cls.lpszClassName = L"NotaClapEditor";
        if (!RegisterClassW(&cls) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS) return false;

        const auto caption = core::utf8ToPath(title).wstring();
        handle_ = CreateWindowExW(0, cls.lpszClassName, caption.c_str(), kStyle, CW_USEDEFAULT, CW_USEDEFAULT, 1, 1,
            nullptr, nullptr, cls.hInstance, nullptr);
        if (!handle_) return false;
        resize(width, height);
        parent.win32 = handle_;
        return true;
    }

    void resize(uint32_t width, uint32_t height) override {
        RECT bounds{0, 0, static_cast<LONG>(width), static_cast<LONG>(height)};
        AdjustWindowRectExForDpi(&bounds, style_, FALSE, 0, GetDpiForWindow(handle_));
        SetWindowPos(handle_, nullptr, 0, 0, bounds.right - bounds.left, bounds.bottom - bounds.top,
            SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
    }

    double scale() const override { return GetDpiForWindow(handle_) / 96.0; }

    void allowResize() override {
        style_ |= WS_THICKFRAME | WS_MAXIMIZEBOX;
        SetWindowLongPtrW(handle_, GWL_STYLE, static_cast<LONG_PTR>(style_));
    }

    bool size(uint32_t& width, uint32_t& height) const override {
        RECT bounds{};
        if (!GetClientRect(handle_, &bounds)) return false;
        width = static_cast<uint32_t>(bounds.right);
        height = static_cast<uint32_t>(bounds.bottom);
        return true;
    }

    void show() override {
        ShowWindow(handle_, SW_RESTORE);
        SetForegroundWindow(handle_);
    }

    bool poll() override { return IsWindowVisible(handle_) != FALSE; }

  private:
    static LRESULT CALLBACK windowProc(HWND window, UINT message, WPARAM wParam, LPARAM lParam) {
        if (message == WM_CLOSE) {
            ShowWindow(window, SW_HIDE);
            return 0;
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    static constexpr DWORD kStyle = WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_CLIPCHILDREN;
    DWORD style_ = kStyle;
    HWND handle_ = nullptr;
};

} // namespace

std::unique_ptr<ClapWindow> makeWindow() {
    return std::make_unique<Win32Window>();
}

} // namespace nota::pluginhost::detail::clap
