# Packet bytes in analytical exports

Frame bytes and additional packet buffers are independently selectable. Both require copying packet-owned memory before a background writer can use it. Leaving these options disabled keeps field-only exports smaller and avoids those copies. Enable frame bytes to preserve the captured frame and additional buffers to preserve reassembled or decoded data associated with the packet.

[Exporter content options](../../NetworkInspector.Exporters/EXPORTER_GUIDE.md)
