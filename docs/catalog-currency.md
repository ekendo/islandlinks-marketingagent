# Catalog and currency compatibility

Use Add physical product for locally managed goods, Add digital product for
software, e-books, video, music, courses or other downloads, and Import
SellReady for items managed in SellReady. Digital download URLs are optional.
Marketing Agent stores the link without fetching it. Imported records retain
their SellReady identity, and the two manual creation routes create new IDs.
The migration adds an optional digital format and marks existing software
records as software without changing their old kind, ID or link.

The currency table uses the 165 codes and storage precisions in the
[public SellReady v1 fixture](https://github.com/ekendo/islandlinks-sellready/blob/9287a138acbc320c415a437fa9911d8a11a8a5ed/core-domain/src/test/resources/currency-scales-v1.txt).
The fixture SHA-256 is 5027424a512e55559363619a44752fe5e7a9490f04f12e02060c910c0d1efd29.
Codes and decimal places come from that fixture. The browser supplies symbols
and number formatting through Intl. An ISO code remains visible beside the
amount. When the browser lacks a distinct symbol, it uses the code. Codes
outside the fixture retain the previous browser-based precision for historical
Marketing Agent records.

This intentionally preserves SellReady's storage precision when newer Intl
defaults disagree, for example three decimal places for IQD. The client never
converts amounts between currencies. Changing the currency in a manual form
clears its entered amounts.
