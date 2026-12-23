# EMBED Dashboard - Changelog

## Unreleased

### Bug Fixes
- Improved UniFi CEF event parsing and the Network Diagnostics event details view.

## Version 2.29.2 (Release)
**Date:** 2026-12-07

### New Features & Improvements
- Added the Network Diagnostics tab for collecting, filtering, and reviewing UniFi CEF events.
- Added reader row actions for ping, SQL and UniFi checks, full refresh, and reader details.
- Added detailed Access Point views, manual IP entries, and improved range-scan filtering.
- Improved Access Point and reader details, including documented UniFi radio information.
- Updated the installer installation directory.

## Version 2.26.7 (Release)
**Date:** 2026-12-04

### New Features & Improvements
✨ **Remote Desktop Connection Enhancement**
   - Connections now use the currently authenticated Windows session
   - Eliminated credential prompt dialog for faster connections
   - Improved security by leveraging existing Windows authentication
   - Users no longer need to manually enter passwords for RDP

### Bug Fixes
- Fixed: Remote Desktop always prompting for credentials

### Technical Details
- **Modified Files:**
  - src\EmbedDashboard\MainWindow.Devices.cs
    - Updated ConnectDevice_Click() method
    - Added new LaunchRdpWithCurrentSession() method

- **Build Configuration:**
  - Framework: .NET 11.0 Windows
  - Platform: x64 (self-contained)
  - Configuration: Release (optimized)

### Installation
Download: EMBED-Services-Dashboard-2.26.7-x64.msi

### Previous Release
v2.26.6: Added monitored services and improved handling of service recovery and auto-start attempts.

---
