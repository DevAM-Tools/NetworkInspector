# Signal Messages

### Numeric signal values

- **REQ-SIGNAL-DECODE** — A configured signal shall decode signed integers and IEEE 754 floats before applying factor and offset.
  - **Done when:** A parsed frame exposes a negative scaled integer, a single-precision value, and a double-precision value. Signed raw children preserve the sign and floating-point raw children preserve the bits.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [SignalMessageBits.cs](../../NetworkInspector.Protocols/SignalMessage/SignalMessageBits.cs) `SignalMessageBits.ToPhysical`

- **REQ-SIGNAL-LEGACY** — A profile that omits the signal value type shall continue to decode the signal as unsigned.
  - **Done when:** Loading a signal without a value type succeeds without a warning and selects unsigned decoding.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [SignalMessageCompiler.cs](../../NetworkInspector.Protocols/SignalMessage/SignalMessageCompiler.cs) `SignalMessageCompiler._TryParseValueType`

- **REQ-SIGNAL-ENCODE** — A structured frame shall encode a physical value in the signal's configured numeric representation and byte order.
  - **Done when:** A frame containing scaled negative torque, a little-endian float and a big-endian double has the expected wire bytes.
  - **State:** active · **Met:** ✅
  - **Proof:** test
  - **Built in:** [SignalMessageLayer.cs](../../NetworkInspector.FrameBuilder/Layers/Application/SignalMessageLayer.cs) `SignalMessageLayer._EncodeLayout`
