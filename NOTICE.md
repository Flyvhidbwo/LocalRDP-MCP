# Licensing and attribution

The [MIT license](LICENSE) covers LocalRDP MCP, including the v1.2.0 source and the corresponding Windows distribution.

## Third-party software

The modified Windows RDP host in `vendor/LocalRDP` is derived from [charles-cty/LocalRDP](https://github.com/charles-cty/LocalRDP/tree/eb555fc9a8a2c2b0afe44f7380470d26c66443c0). The original [MIT license and copyright notice](vendor/LocalRDP/LICENSE) are included in both the source tree and Windows distribution.

Changes include the child-session readiness handshake, off-screen viewer placement, read-only preview lifecycle, and coordination with the local tray process. The Windows runtime uses the installed Remote Desktop ActiveX control. It does not distribute Microsoft's RDP client binaries.
