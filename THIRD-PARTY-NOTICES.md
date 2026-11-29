# Third-party notices

This repository includes the third-party material below under the terms shown with it.

## Common passwords

`src/NCode.Identity.OpenId.Authentication/Passwords/common-passwords.txt`, the list of common passwords that the
password policy refuses, is derived from `Passwords/Common-Credentials/100k-most-used-passwords-NCSC.txt` of SecLists
(<https://github.com/danielmiessler/SecLists>) at commit `1a7bb9127eca9e6ff2fc0301c597fe6e16a0cb56`. It contains the
entries of at least eight characters, lower-cased and without duplicates, as `build/Update-CommonPasswords.ps1`
produces them.

The source is the UK National Cyber Security Centre's list of the 100,000 most common passwords in Have I Been Pwned's
Pwned Passwords (<https://haveibeenpwned.com/Passwords>), which is free and open source for everyone to use.

Contains public sector information licensed under the Open Government Licence v3.0.
See <https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/>.

SecLists is distributed under the following license:

```text
MIT License

Copyright (c) 2018 Daniel Miessler

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Inter

The wordmark "NCode Identity" and the descriptor line under it, in the lockups under `brand/lockup/`, on the cards
under `brand/github/` and `brand/social/` and as path data in `brand/outlines.json`, are set in Inter Display Medium
and Inter Display Regular of Inter 4.1 (<https://github.com/rsms/inter>) and converted to outlines. NCodeGroup/brand
(<https://github.com/NCodeGroup/brand>) produces them from the release's `Inter-4.1.zip`, whose SHA-256 its kit's source
pins, and `brand/` vendors them from one of its releases.

Inter is distributed under the following license:

```text
Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
http://scripts.sil.org/OFL

-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION AND CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

## Instrument Sans

The interface typeface of the frontends, `frontend/packages/brand/vendor/fonts/instrument-sans-latin-wdth-normal.woff2`
and `instrument-sans-latin-ext-wdth-normal.woff2`, with its italic, `instrument-sans-latin-wdth-italic.woff2` and
`instrument-sans-latin-ext-wdth-italic.woff2`, which every app's build ships in `assets/`, is Instrument Sans
(<https://github.com/Instrument/instrument-sans>), from `@fontsource-variable/instrument-sans` 5.3.0 as NCode Brand
0.13.0 (<https://github.com/NCodeGroup/brand>) ships it. NCode Brand's stylesheet that declares it, `css/fonts.css`, is
under the Apache License 2.0, as this repository is.

```text
Copyright 2022 The Instrument Sans Project Authors (https://github.com/Instrument/instrument-sans)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
```

The full license is `frontend/packages/brand/vendor/fonts/OFL-Instrument-Sans.txt`, which every app's build ships as
`assets/OFL-Instrument-Sans-<hash>.txt`.

## Martian Mono

The code typeface of the frontends, `frontend/packages/brand/vendor/fonts/martian-mono-latin-wdth-normal.woff2` and
`martian-mono-latin-ext-wdth-normal.woff2`, which every app's build ships in `assets/`, is Martian Mono
(<https://github.com/evilmartians/mono>), from `@fontsource-variable/martian-mono` 5.3.0 as NCode Brand 0.13.0
(<https://github.com/NCodeGroup/brand>) ships it.

```text
Copyright 2020 The Martian Mono Project Authors (https://github.com/evilmartians/mono)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
```

The full license is `frontend/packages/brand/vendor/fonts/OFL-Martian-Mono.txt`, which every app's build ships as
`assets/OFL-Martian-Mono-<hash>.txt`.
