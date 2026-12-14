# Local tracing benchmark

These timings were collected on one stylized transparent PNG, `4c1a6f1d-a824-454e-906d-bb63702a840d.png` (1,099 × 1,431 pixels, 1,572,669 pixels). Resized PNG copies preserved the aspect ratio and alpha channel. Each scale was converted once with the default `Config` and the current VTracer pipeline. The measurements exclude image decoding and HTTP upload. They are a single-image reference, not a general guarantee.

| Long edge | Trace dimensions | Pixels | Conversion time |
| ---: | ---: | ---: | ---: |
| 64 | 49 × 64 | 3,136 | 0.18 s |
| 96 | 74 × 96 | 7,104 | 0.40 s |
| 144 | 111 × 144 | 15,984 | 1.74 s |
| 216 | 166 × 216 | 35,856 | 6.60 s |
| 256 | 197 × 256 | 50,432 | 11.40 s |
| 288 | 221 × 288 | 63,648 | 15.94 s |
| 324 | 249 × 324 | 80,676 | 18.28 s |
| 360 | 276 × 360 | 99,360 | 22.99 s |
| 384 | 295 × 384 | 113,280 | 28.69 s |
| 486 | 373 × 486 | 181,278 | Over 30 s; stopped at 49% segmentation |

The full-size file also completed in the web app and produced a 1.21 MB SVG. Its successful request took about 66 minutes. Two older overlapping requests later logged client disconnects after roughly two hours.

The main delay is color-region segmentation. On the 360 px sample, progress reached 50% in about 0.13 s and then spent about 21 s before advancing. At 384 px it spent about 26 s between 50% and 55%. Image pixel count and detail both matter; compressed PNG size alone is a poor runtime predictor.

The UI's default Auto size caps the long edge at 224 px, which the reference curve estimates at about 9 seconds. The estimate is calibrated to this one image and should be read as a rough guide. The SVG keeps the original width and height through a `viewBox`, so a reduced trace still scales to the original image dimensions.
