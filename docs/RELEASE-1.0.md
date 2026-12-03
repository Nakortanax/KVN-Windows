# Release 1.0 (2026-12-03)
Built on the Windows laptop using .NET SDK 8.0.428 and Inno Setup 6.7.4.
Manual protocol selection. Installer destination Program Files\KVN, desktop/start menu shortcut. No auto-start; preserves user settings.
Native dependencies copied unchanged from the 0.3.2 test package:
- amneziawg.exe C7EDC12D6319B72D233E96FB1D8C1963E0FD95226504F9A8430BD6D0C00EC3F9
- awg.exe CFAF4246A1909C8CFF2AA3B8AA4E6D3676BBCDE9BEA735301D7F7915D9421491
- client.exe CE3C95A1325AE11917A56531A19A42DBD7B3ACC47C5F09D8518F730F0E08979D
- wintun.dll E5DA8447DC2C320EDC0FC52FA01885C103DE8C118481F683643CACC3220DAFCE
CSQTT source from the local native-vk build; Rust 1.97.1, x86_64-pc-windows-gnu toolchain used for prior client build. AWG unchanged from the November 20 3.1.0 baseline.
Tests passed: compile, profile selftest, WPF startup smoke test, installer compile. Native engine and real installer not executed in this release build to preserve the running VPN.
Release SHA256:
e00756f0df5a6eec5c088de69a9f90ef624e898904bf721ad034e4639d23d9bb *KVN-Windows-1.0-Setup-x64.exe
a1af23638e8b1c59f9bc5274c433f382d34633c1d4ef663396c1bd9e70a01003 *KVN-Windows-1.0-x64.zip
