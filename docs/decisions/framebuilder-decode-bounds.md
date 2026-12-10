<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Decision — Fixed format bounds for reading wire frames in NetworkInspector.FrameBuilder

**Status:** superseded (the unbuilt FrameBuilder decode specification was retired so a future redesign starts from scratch)

**Context:** The frame builder reads existing wire frames back into layer values
([REQ-FRAME-DECODE](../../spec/requirements/frame.md)). The bytes may come from a capture and are untrusted. The
repository rule ([`custom_instructions.md`](../../custom_instructions.md) § Trust-boundary limits) declares every bound
on untrusted input as a `LimitDefinition` of `NetworkInspector.Limits`, exposed as a setting. The frame builder depends
only on `NetworkInspector.Values` ([REQ-FRAME-NO-CORE](../../spec/requirements/frame.md)) and has no settings surface.
Reading cost grows with the input length except in two places: nested layers (tunnels, extension headers) and DNS name
compression pointers, which can point in a loop.

**Decision:** The decoder uses fixed bounds that follow from the wire format, with no user setting and no new
dependency: at most `FrameLimits.MaxSupportedDepth` (32) layers per frame, the same bound the builder already applies
to stacks; and a DNS compression pointer must point strictly backward, so every name walk ends within the message.
Both bounds are constants with a `FACT:` or `TUNE:` reason comment at their declaration. A frame beyond them is
rejected with a result that names the layer and the cause ([REQ-FRAME-DECODE-BOUNDS](../../spec/requirements/frame.md)).

**Reasons:**
1. The frame builder runs inside the caller's process on bytes the caller already holds; the input size is the
   caller's choice, and every other read is linear in it.
2. The only amplification (a DNS pointer loop) is removed by a format rule, not by a tunable number.
3. A settings dependency would force every caller to pass a settings object to a library that otherwise needs none.

**Rejected:**
- **Declared limits through `NetworkInspector.Limits`:** consistent with the repository rule and raisable by a setting,
  but adds a dependency and a settings parameter to every decode call, for bounds no realistic frame reaches.

**Consequences:** The two bounds can change only with a new release. This is the one documented exception to the
trust-boundary limit rule for this package. Owner answer of 2026-12-01 to Q-FRAME-DECODE-LIMITS (option A).
