<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Units

- Binary prefixes for bytes: `Ki` = 2¹⁰, `Mi` = 2²⁰, `Gi` = 2³⁰, `Ti` = 2⁴⁰. **Source:** IEC 80000-13 § 4. The decimal SI
  prefixes `k`, `M`, `G`, `T` mean 10³ to 10¹² (SI Brochure, 9th edition, § 3); written before `B` they are read as either
  power by different tools, so the product refuses them for bytes (REQ-LIMIT-REFUSALS).
- `k` is the SI symbol for kilo; `K` is no SI prefix. **Source:** SI Brochure § 3.
- A day has 86,400 s in Unix time, a week 7 days. A month (28 to 31 days) and a year (365 or 366 days) have no fixed length,
  so they are no units of a duration limit (REQ-LIMIT-UNITS-READY). **Source:** ISO 8601-1 § 3.1.2.
