# Batch hand-off

A background exporter fills one batch while its writer drains another. When both are occupied, the producer waits. This bounds the number of live batches and lets the caller release packet memory immediately after handing off a batch. Finish joins the writer before it emits file trailers or closes the target. Synchronous mode uses the same hand-off and writes on the calling thread.

[Exporter implementation guide](../../NetworkInspector.Exporters/EXPORTER_GUIDE.md)
