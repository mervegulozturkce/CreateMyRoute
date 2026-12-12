// ============================================================
// route-map.js — rotayı haritada çizer (Leaflet + OpenStreetMap)
// İçindekiler:
//   - draw: .route-map kutusunun data-map JSON'undan (Services/RouteMap.cs) çizgiler, işaretler ve renk açıklaması
//   - Kapalı (collapse) kutudaki harita açılınca çizilir; Leaflet görünmeyen kutuda boyut hesaplayamaz
// ============================================================
(function () {
    // Araç türüne göre çizgi rengi
    const colors = {
        'Metro': '#d32f2f', 'Marmaray': '#6d4c41', 'Tramvay': '#1565c0', 'Füniküler': '#7b1fa2', 'Teleferik': '#7b1fa2',
        'Otobüs': '#ef6c00', 'Minibüs': '#00897b', 'Dolmuş': '#00897b', 'Vapur': '#0288d1', 'Yürüme': '#616161', 'Araba': '#283593'
    };
    const markerStyle = {
        start: { color: '#1b5e20', fillColor: '#43a047', radius: 9, label: 'Başlangıç' },
        end: { color: '#b71c1c', fillColor: '#e53935', radius: 9, label: 'Varış' },
        transfer: { color: '#212121', fillColor: '#ffffff', radius: 6, label: 'Aktarma' },
        place: { color: '#2e7d32', fillColor: '#ffd54f', radius: 8, label: 'Gezilecek yer' }
    };

    // Durak / yer adları HTML olarak değil düz metin olarak gösterilir
    function text(s) {
        const span = document.createElement('span');
        span.textContent = s;
        return span;
    }

    function draw(el) {
        if (el._map) {
            el._map.invalidateSize();
            return;
        }
        const data = JSON.parse(el.dataset.map);
        const map = L.map(el);
        el._map = map;
        L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
            maxZoom: 19,
            attribution: '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> katkıda bulunanlar'
        }).addTo(map);

        const all = [];
        const used = new Set();
        for (const leg of data.legs) {
            if (leg.points.length < 2)
                continue;
            const walk = leg.vehicle === 'Yürüme';
            L.polyline(leg.points, {
                color: colors[leg.vehicle] || '#333333', weight: walk ? 3 : 5, opacity: 0.85, dashArray: walk ? '4 8' : null
            }).bindTooltip(text(walk ? `Yürüme: ${leg.from} → ${leg.to}` : `${leg.line ? `${leg.line} (${leg.vehicle})` : leg.vehicle}: ${leg.from} → ${leg.to}`))
              .addTo(map);
            all.push(...leg.points);
            used.add(leg.vehicle);
        }
        for (const m of data.markers) {
            const style = markerStyle[m.kind];
            L.circleMarker(m.point, { color: style.color, fillColor: style.fillColor, fillOpacity: 1, weight: 2, radius: style.radius })
                .bindTooltip(text(`${style.label}: ${m.name}`))
                .addTo(map);
            all.push(m.point);
        }
        if (all.length === 0) {
            el.style.display = 'none';
            return;
        }
        map.fitBounds(all, { padding: [24, 24] });
        if (data.missingStops > 0) {
            const note = document.createElement('p');
            note.className = 'small text-muted mb-0 mt-1';
            note.textContent = `${data.missingStops} durağın konumu bilinmiyor; haritada atlandı (çizgi o duraklarda kestirmeden geçer).`;
            el.after(note);
        }

        // Renk açıklaması: yalnızca bu rotada geçen araç türleri
        const legend = L.control({ position: 'bottomleft' });
        legend.onAdd = function () {
            const div = L.DomUtil.create('div', 'route-map-legend');
            for (const vehicle of used) {
                const row = document.createElement('div');
                const swatch = document.createElement('span');
                swatch.className = 'route-map-swatch' + (vehicle === 'Yürüme' ? ' walk' : '');
                swatch.style.borderColor = colors[vehicle] || '#333333';
                row.append(swatch, text(vehicle));
                div.append(row);
            }
            return div;
        };
        legend.addTo(map);
    }

    document.querySelectorAll('.route-map').forEach(function (el) {
        const box = el.closest('.collapse');
        if (!box || box.classList.contains('show'))
            draw(el);
        else
            box.addEventListener('shown.bs.collapse', function () { draw(el); });
    });
})();
