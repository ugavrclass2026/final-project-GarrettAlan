# Ad video title cards

Text cards for the Table Top ad: Lilita One on a generated dusk-skyline background, accent words in the avatar palette (violet for `{TINY}`, yellow for `[GIANTS]`). Each card also has a transparent bottom-right overlay version to lay over footage.

## Edit the text and re-export

```
python project-website/ad-video/serve.py
```

Open http://localhost:8765/editor.html (needs internet for the Google fonts). Edits save to `cards.json` as you type. **Export PNGs** rewrites `png/` with `<file>.png` (1920×1080) and `<file>-overlay.png` (transparent). You can also edit `cards.json` by hand and reload the page.

Opening `editor.html` straight from disk also works. Edits are then kept in that browser only, and Export downloads the PNGs instead of writing them to `png/`.

## Cards

In `cards.json` order: 01-city, 02-street, 03-shrink, 04-friends, 05-tiny, 06-hide, 07-giants, 08-end ("HIDE AND SHRINK" / "A tiny game of hide and seek."). Only the cards with `"overlay": true` (01, 06, 07) have a bottom-right overlay version.
