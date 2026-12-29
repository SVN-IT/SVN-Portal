// Đọc danh sách Variant/Color đang active từ SM_Sakura_ProductVariant (qua
// /api/sakura/config/variants) — thay cho hardcode Blue/Pink/Green lặp lại ở từng trang
// (SnLabel/History/CartonSnReprint/CartonSnHistory/Middle InputResult/BackPanel Laser). Thêm màu
// mới trong DB là các trang này tự hiện ra, không cần sửa file nào trong số đó.
//
// KHÔNG lưu localStorage — mỗi lần TẢI TRANG mới đều gọi lại API (đảm bảo luôn thấy đúng dữ liệu
// mới nhất nếu Admin vừa sửa DB), nhưng chỉ gọi ĐÚNG 1 LẦN trong suốt vòng đời trang dù nhiều chỗ
// code cùng gọi tới (nhiều lời gọi dùng chung 1 Promise).
(function () {
    let cachedPromise = null;

    // Slug hoá tên màu thành class CSS hợp lệ (chữ thường, ký tự lạ/khoảng trắng -> "-"), VD
    // "Shibo Leather" -> "shibo-leather". Màu MỚI thêm qua DB sẽ có class riêng nhưng CHƯA có CSS
    // (--sn-xxx/.swatch-dot.xxx) định nghĩa màu thật — hiện tạm màu xám trung tính (xem CSS fallback
    // ở các trang đang dùng .swatch-dot) cho tới khi ai đó bổ sung CSS cho đúng slug này.
    function slugify(name) {
        return (name || '').toLowerCase().trim().replace(/[^a-z0-9]+/g, '-').replace(/(^-+|-+$)/g, '') || 'other';
    }

    // Bảng từ màu cơ bản (tiếng Anh) -> hex — dùng để TỰ SUY màu chấm dot/badge cho những màu MỚI
    // chưa có CSS tay riêng (.swatch-dot.xxx / .color-badge.xxx), bằng cách quét từ khoá màu nằm
    // trong cột Description của SM_Sakura_ProductVariant. VD Description "Shibo - Forest Brown" ->
    // khớp từ "brown" -> #8b5e34. Thêm màu mới hoàn toàn không có trong bảng này (VD "Forest Brown"
    // đã có "brown" nên OK, nhưng "Titanium" thì không) vẫn rơi về màu xám mặc định như trước đây —
    // khi đó chỉ cần thêm 1 dòng vào bảng này (không cần sửa CSS ở từng trang).
const BASE_COLOR_HEX = {
    // Xanh dương / xanh lam
    blue: '#2f5ea8', navy: '#1e3a5f', teal: '#0f766e', cyan: '#0891b2',
    skyblue: '#3b82c4', royalblue: '#1d4ed8', cobalt: '#1e40af',
    denim: '#3d5a80', slate: '#475569', steelblue: '#4a6fa5',
    turquoise: '#14b8a6', indigo: '#4338ca', midnight: '#0f172a',

    // Xanh lá
    green: '#059669', olive: '#556b2f', forest: '#166534',
    emerald: '#10b981', jade: '#00875a', mint: '#4fd1c5',
    lime: '#84cc16', chartreuse: '#a3e635', seagreen: '#2e8b57',

    // Hồng / đỏ
    pink: '#c15b83', red: '#c8102e', maroon: '#7f1d1d', crimson: '#c8102e',
    rose: '#e11d48', ruby: '#9b111e', wine: '#722f37', burgundy: '#6d1b2f',
    coral: '#e07a5f', salmon: '#e08e79', magenta: '#a3115f', fuchsia: '#a3115f',

    // Nâu / be
    brown: '#8b5e34', tan: '#b08968', beige: '#a68a64', khaki: '#a68a64',
    chocolate: '#5c3a21', rust: '#a0522d', mustard: '#b8860b', peach: '#e8a87c',
    cream: '#e8dcc8', ivory: '#e8e2d0',

    // Trung tính
    black: '#1f2937', white: '#9ca3af', gray: '#6b7280', grey: '#6b7280', silver: '#9ca3af',
    charcoal: '#374151',

    // Vàng / cam
    gold: '#b8860b', yellow: '#d4a017', orange: '#c2632a', amber: '#c98a1f',

    // Tím
    purple: '#7c3aed', violet: '#7c3aed', lavender: '#8678b0', plum: '#6b3f69'
};

    // Quét TỪNG TỪ trong text (Description, fallback ColorName), trả về hex của từ màu cơ bản
    // KHỚP CUỐI CÙNG tìm thấy (ưu tiên từ đứng sau, vì mô tả thường viết "Tên - Màu thật", VD
    // "Shibo - Forest Brown" hay "FOLIO GREEN" đều có từ màu ở cuối câu).
    function resolveBaseColorHex(text) {
        if (!text) return null;
        const words = String(text).toLowerCase().match(/[a-z]+/g) || [];
        let hex = null;
        for (const w of words) { if (BASE_COLOR_HEX[w]) hex = BASE_COLOR_HEX[w]; }
        return hex;
    }

    function fetchVariants(basePath) {
        if (!cachedPromise) {
            cachedPromise = fetch(`${basePath || ''}/api/sakura/config/variants`)
                .then(res => res.json())
                .then(body => (body && body.ok && Array.isArray(body.data)) ? body.data : [])
                .catch(() => []);
        }
        return cachedPromise;
    }

    async function getVariants(basePath) {
        return await fetchVariants(basePath);
    }

    // Các slug ĐÃ có CSS tay riêng (màu chỉnh tay cho đẹp: box-shadow/tông màu riêng) — những màu
    // này KHÔNG cần hex tự suy, cứ để CSS ở từng trang lo (xem .swatch-dot.blue/.color-badge.blue
    // v.v.). Slug nào KHÔNG nằm trong đây thì hex (nếu suy ra được) do trang tự set inline style.
    const CURATED_CLASSES = new Set(['blue', 'pink', 'green']);

    function buildMeta(v) {
        const cls = slugify(v.colorName);
        return {
            name: v.colorName,
            cls,
            hex: CURATED_CLASSES.has(cls) ? null : resolveBaseColorHex(v.description || v.colorName)
        };
    }

    // Variant Code (VD "00") -> { name, cls, hex } — dùng cho trang gắn theo Variant Code.
    async function getMetaByVariant(basePath) {
        const variants = await fetchVariants(basePath);
        const map = {};
        variants.forEach(v => { map[v.variantCode] = buildMeta(v); });
        return map;
    }

    // Tên màu chữ thường (VD "blue") -> { name, cls, hex } — dùng cho trang gắn theo TÊN màu (VD
    // Carton lưu thẳng "Blue" trong DB, không lưu Variant Code).
    async function getMetaByColorName(basePath) {
        const variants = await fetchVariants(basePath);
        const map = {};
        variants.forEach(v => { map[(v.colorName || '').toLowerCase()] = buildMeta(v); });
        return map;
    }

    window.SakuraVariantConfig = { getVariants, getMetaByVariant, getMetaByColorName, slugify };
})();
