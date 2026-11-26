# Signal Message tests

### TEST-SIGNAL-DECODE

- **Proves:** REQ-SIGNAL-DECODE
- **Class:** boundary
- **Layer:** integration
- **Content:** Decode fixed payloads for a signed 12-bit all-ones pattern, little-endian float32 and big-endian float64. Verify physical fields, signed raw value, IEEE bit pattern and display precision. Float32 values 0 and 1 with offset 16777216 display as 16777216 and 16777217, respectively.
- **State:** active · **Status:** ✅

### TEST-SIGNAL-LEGACY

- **Proves:** REQ-SIGNAL-LEGACY
- **Class:** absence
- **Layer:** unit
- **Content:** Compile a profile with no value type. It keeps an unsigned signal and emits zero warnings. Through profile registration and decoding, both a missing and a null type resolve the 8-bit pattern FF to 255 with legacy two-decimal text and its unsigned value name.
- **State:** active · **Status:** ✅

### TEST-SIGNAL-ENCODE

- **Proves:** REQ-SIGNAL-ENCODE
- **Class:** happy
- **Layer:** unit
- **Content:** Encode known physical values in a structured layout and inspect the actual wire bytes for signed torque, float32 and float64 in both byte orders across the layout. An unsigned 64-bit field encodes 2^63 and the next representable double as 0x8000000000000000 and 0x8000000000000800. Both physical −1 and raw UInt64.MaxValue emit all ones.
- **State:** active · **Status:** ✅
