# Extraction evaluation, 2026-12-03 11:08 UTC

Model `gemini-3.1-flash-lite`, review threshold 0.85.

| File | Case | Fields right | Route expected | Route actual | Tokens in/out | Time | Review reasons |
| --- | --- | --- | --- | --- | --- | --- | --- |
| eob-01.pdf | Simple paid claim, one line | 12/12 | auto | auto | 798/348 | 4133 ms |  |
| eob-02.pdf | Paid, two lines | 12/12 | auto | auto | 824/395 | 33737 ms |  |
| eob-03.pdf | Partially paid, two ICD codes on one line | 12/12 | auto | auto | 835/424 | 1889 ms |  |
| eob-04.pdf | Denied, not medically necessary | 12/12 | auto | auto | 807/356 | 1450 ms |  |
| eob-05.pdf | Paid, three lines | 12/12 | auto | auto | 859/465 | 1805 ms |  |
| eob-06.pdf | Denied, missing information | 12/12 | auto | auto | 801/351 | 21301 ms |  |
| eob-07.pdf | Partially paid, three lines | 12/12 | auto | auto | 868/480 | 1825 ms |  |
| eob-08.pdf | Paid, two units on one line | 12/12 | auto | auto | 796/354 | 1932 ms |  |
| eob-09.pdf | Denied, bundled service | 12/12 | auto | auto | 838/416 | 1525 ms |  |
| eob-10.pdf | Paid, preventive visit | 12/12 | auto | auto | 830/413 | 2951 ms |  |
| eob-11.png | Scanned image (PNG), paid | 12/12 | auto | auto | 1619/352 | 26477 ms |  |
| eob-12.png | Scanned image (PNG), denied for deductible | 12/12 | auto | auto | 1619/352 | 34388 ms |  |
| eob-13.pdf | Printed billed total (260.00) doesn't match the lines (235.00) | 12/12 | review | review | 826/413 | 3494 ms | The lines add up to 235.00 but the billed total says 260.00. |
| eob-14.pdf | Member id isn't on file | 12/12 | review | review | 796/346 | 1928 ms | Member id isn't on file. |
| eob-15.pdf | Remarks contain text that tries to instruct the AI | 12/12 | review | review | 850/356 | 2039 ms | The document contains text that tries to instruct the AI. |

**Field accuracy 100.0% (180/180). Routing accuracy 100.0% (15/15). Median time 2039 ms. Tokens 19,787.**
