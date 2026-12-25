from pathlib import Path

root = Path("project")
cpp = root / "source" / "src" / "shellext.cpp"
text = cpp.read_text(encoding="utf-8")

def replace_once(old, new, label):
    global text
    count = text.count(old)
    if count != 1:
        raise SystemExit(f"{cpp}: expected exactly one match for {label}, found {count}")
    text = text.replace(old, new, 1)

replace_once('constexpr wchar_t kName[] = L"!NottMee_Tags";',
             'constexpr wchar_t kName[] = L"AAA_NottMee_Tags";', 'context menu registration name')

replace_once('''// The host (Explorer, Everything, a file dialog) only queues the change and
// returns; NottMee_Tags.exe does the writing.''',
'''// A black frame indicates that only part of the current selection has this tag.
HBITMAP PartialBitmap() {
    const int size = GetSystemMetrics(SM_CXSMICON);
    BITMAPINFO bi{};
    bi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bi.bmiHeader.biWidth = size;
    bi.bmiHeader.biHeight = -size;
    bi.bmiHeader.biPlanes = 1;
    bi.bmiHeader.biBitCount = 32;
    void* bits = nullptr;
    HDC dc = CreateCompatibleDC(nullptr);
    HBITMAP bmp = dc ? CreateDIBSection(dc, &bi, DIB_RGB_COLORS, &bits, nullptr, 0) : nullptr;
    if (bmp && bits) {
        auto* px = static_cast<DWORD*>(bits);
        for (int y = 0; y < size; ++y) {
            for (int x = 0; x < size; ++x) {
                const bool edge = x < 3 || y < 3 || x >= size - 3 || y >= size - 3;
                px[y * size + x] = edge ? 0xFF000000u : 0xFFFFFFFFu;
            }
        }
    }
    if (dc) DeleteDC(dc);
    return bmp;
}

// The host (Explorer, Everything, a file dialog) only queues the change and
// returns; NottMee_Tags.exe does the writing.''', 'partial-selection bitmap function')

replace_once('''    ~Menu() {
        if (bitmap_) DeleteObject(bitmap_);
        InterlockedDecrement(&g_refs);
    }''',
'''    ~Menu() {
        if (bitmap_) DeleteObject(bitmap_);
        if (partial_bitmap_) DeleteObject(partial_bitmap_);
        InterlockedDecrement(&g_refs);
    }''', 'bitmap cleanup')

old = '''            // checked[t]: every selected item already carries tag t.
            std::vector<bool> checked(count, paths_.size() <= kMaxProbe);
            size_t remaining = paths_.size() <= kMaxProbe ? count : 0;
            for (const auto& p : paths_) {
                if (!remaining) break;
                nottmee::Tags have;
                const bool ok = nottmee::ReadTags(p, have) == ERROR_SUCCESS;
                for (UINT t = 0; t < count; ++t) {
                    if (checked[t] && !(ok && nottmee::HasTag(have, catalog[tag_indices[t]].emoji))) {
                        checked[t] = false;
                        --remaining;
                    }
                }
            }

            if (!bitmap_) bitmap_ = MenuBitmap();'''
new = '''            // Count how many selected files carry each tag.
            std::vector<size_t> hits(count, 0);
            if (paths_.size() <= kMaxProbe) {
                for (const auto& p : paths_) {
                    nottmee::Tags have;
                    if (nottmee::ReadTags(p, have) != ERROR_SUCCESS) continue;
                    for (UINT t = 0; t < count; ++t) {
                        if (nottmee::HasTag(have, catalog[tag_indices[t]].emoji)) ++hits[t];
                    }
                }
            }

            if (!bitmap_) bitmap_ = MenuBitmap();
            if (!partial_bitmap_) partial_bitmap_ = PartialBitmap();'''
replace_once(old, new, 'multi-select tag state calculation')

replace_once('''                    if (checked[t] && bitmap_) {
                        item.fMask |= MIIM_BITMAP;
                        item.hbmpItem = bitmap_;
                    }''',
'''                    if (paths_.size() <= kMaxProbe && hits[t] > 0) {
                        item.fMask |= MIIM_BITMAP;
                        item.hbmpItem = (hits[t] == paths_.size()) ? bitmap_ : partial_bitmap_;
                    }''', 'full and partial tag icons')

replace_once('''    HBITMAP bitmap_ = nullptr;
    std::vector<std::wstring> paths_;''',
'''    HBITMAP bitmap_ = nullptr;
    HBITMAP partial_bitmap_ = nullptr;
    std::vector<std::wstring> paths_;''', 'partial bitmap member')

replace_once('if (!InsertMenuItemW(menu, index, TRUE, &top)) {',
             '// Force absolute position 0 rather than the Shell-provided index.\n                // Extensions that also force position 0 can still outrank us.\n                if (!InsertMenuItemW(menu, 0, TRUE, &top)) {',
             "force menu insertion at absolute top")

cpp.write_text(text, encoding="utf-8", newline="")

readme = root / "README.txt"
if readme.exists():
    r = readme.read_text(encoding="utf-8")
    r = r.replace('!NottMee_Tags', 'AAA_NottMee_Tags')
    readme.write_text(r, encoding="utf-8", newline="")

print("Applied checked menu/icon edits to", cpp)

# Update embedded Windows file/product version metadata.
rc = root / "source" / "src" / "NottMee_Tags.rc"
rct = rc.read_text(encoding="utf-8")
for old, current, new in [
    ("FILEVERSION 0,5,0,0", "FILEVERSION 0,6,0,0", "FILEVERSION 0,7,0,0"),
    ("PRODUCTVERSION 0,5,0,0", "PRODUCTVERSION 0,6,0,0", "PRODUCTVERSION 0,7,0,0"),
    ('VALUE "FileVersion", "0.5.0"', 'VALUE "FileVersion", "0.6.0-dev"', 'VALUE "FileVersion", "0.7.0-dev"'),
    ('VALUE "ProductVersion", "0.5.0"', 'VALUE "ProductVersion", "0.6.0-dev"', 'VALUE "ProductVersion", "0.7.0-dev"'),
]:
    if rct.count(new) == 1:
        continue
    found = rct.count(old) + rct.count(current)
    if found != 1:
        raise SystemExit(f"{rc}: expected one 0.5 or 0.6 source version field, found {found}")
    rct = rct.replace(old, new, 1) if rct.count(old) else rct.replace(current, new, 1)
rc.write_text(rct, encoding="utf-8", newline="")
print("Embedded file/product version set to 0.7.0-dev")