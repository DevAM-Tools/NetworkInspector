<!-- Copyright © 2026 DevAM. All rights reserved. Licensed under MIT license. See license in the repository root for license information. -->

# Text

Outside facts about characters that the text forms and the failure messages of the product rely on.

## Characters

- ASCII has the 128 characters U+0000 to U+007F; UTF-8 writes each of them as one byte of the same value. **Source:** RFC 20;
  RFC 3629 § 3.
- A Unicode scalar value is a code point outside the surrogate range U+D800 to U+DFFF. UTF-8 writes each scalar value as one
  to four bytes; UTF-16 writes a scalar value above U+FFFF as two code units, a surrogate pair, and a cut between the two
  leaves a lone surrogate that is no character. **Source:** Unicode Standard § 3.9 Unicode Encoding Forms.
- A control character is a code point of the general category Cc: the 65 code points U+0000 to U+001F (C0, line feed and
  escape among them), U+007F (delete), and U+0080 to U+009F (C1, next line U+0085 among them). **Source:** Unicode Standard
  § 4.5 General Category, § 23.1 Control Codes. A failure message replaces each of them in its quote (REQ-VALUES-PARSE-QUOTE,
  REQ-LIMIT-QUOTE-SAFE).
- U+FFFD REPLACEMENT CHARACTER stands for a character that is replaced or cannot be shown; U+2026 is the horizontal ellipsis
  `…`. **Source:** Unicode Standard § 23.8 Specials; Unicode code chart U+2000–U+206F.
- A white space character is a code point with the Unicode property White_Space: 25 code points, U+0009 to U+000D (tab,
  line feed, vertical tab, form feed, carriage return), U+0020 (space), U+0085 (next line), U+00A0 (no-break space), U+1680,
  U+2000 to U+200A, U+2028, U+2029, U+202F, U+205F, and U+3000 (ideographic space). **Source:** Unicode Character Database,
  PropList.txt. Value and limit parsers ignore only four of them (space, tab, CR, LF) around their text.
- Some characters outside Cc also change how a line is shown: the line separator U+2028 (category Zl), the paragraph
  separator U+2029 (Zp), and the explicit bidirectional formatting characters U+202A to U+202E and U+2066 to U+2069 (Cf),
  which reorder the text that follows them. **Source:** Unicode Standard § 5.8 Newline Guidelines; UAX #9 § 2. A failure
  message replaces them in its quote as well (REQ-VALUES-PARSE-QUOTE, REQ-LIMIT-QUOTE-SAFE).
