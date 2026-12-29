/* =============================================================================
   EuroVip · «¿Para qué web es?» (CAMBIO 149 · Multiweb, 16/12/2026)
   -----------------------------------------------------------------------------
   Un mismo BackOffice carga para varias webs: EuroVIP, GrupoVDT de cada país y
   marcas blancas. Cada carga dice para qué webs (o mercados) es.

   Uso en una pantalla:
     <div data-quien-la-ve="EXC"></div>           ← SRV, EXC, TRA o CRU
     EVDestinos.editar('EXC', id)                 ← al abrir el editor (id null = nueva)

   - El bloque se pinta solo y usa los <select> con buscador (Tom Select).
   - Al guardar con EV.post / EVProgreso.conServidor en /Excursiones/Guardar,
     /Traslados/Guardar, /Cruceros/Guardar, /CargaManual/Guardar|Validar y
     /CargaCircuitos/Guardar|Validar se añade «destinos» al JSON (no hace falta
     tocar el guardado de cada pantalla). El servidor lo revisa antes de guardar.
   - Un usuario con webs asignadas solo ve y elige esas webs.
   - En una edición, si no se toca el bloque, la carga sigue como estaba.
   - Sin nada marcado = la ven todas las webs (como hasta ahora).
   ============================================================================= */
(function () {
    'use strict';
    if (window.EVDestinos) return;

    const esc = s => (s ?? '').toString().replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
    const MARCAS = { EUROVIP: 'EuroVIP', GRUPOVDT: 'GrupoVDT', MARCA_BLANCA: 'Marcas blancas', OTRA: 'Otras webs' };
    const BANDERA = { ES: '🇪🇸', DO: '🇩🇴', CO: '🇨🇴', EC: '🇪🇨', US: '🇺🇸', AR: '🇦🇷' };
    const RUTAS = {
        '/excursiones/guardar': 'EXC', '/traslados/guardar': 'TRA', '/cruceros/guardar': 'CRU',
        '/cargamanual/guardar': 'SRV', '/cargamanual/validar': 'SRV', '/cargacircuitos/guardar': 'SRV', '/cargacircuitos/validar': 'SRV'
    };

    let _opc = null;
    const opciones = () => _opc ??= fetch('/DestinosCarga/Opciones', { headers: { Accept: 'application/json' }, credentials: 'same-origin' })
        .then(r => r.ok ? r.json() : Promise.reject(new Error('HTTP ' + r.status)))
        .catch(() => ({ disponible: false, websListas: false, aviso: 'No se pudieron leer las webs. Recarga la página.', mercados: [], webs: [], permiso: { todas: true, webs: [] } }));

    const nombreWeb = (o, id) => (o.webs.find(w => w.id_Web === id) || {}).nombre || ('Web ' + id);

    /** Etiquetas de una carga a partir de sus filas (spCargaDestinoListar). Sin filas = Todas. */
    function etiquetasHtml(o, filas) {
        if (!filas || !filas.length) return '<span class="dw-tag todas"><i class="bi bi-globe2"></i> Todas las webs</span>';
        return filas.map(f => {
            const txt = f.id_Web ? esc(nombreWeb(o, f.id_Web)) : `${BANDERA[f.mercado] || ''} ${esc(f.mercado_Nombre || f.mercado)}`;
            return `<span class="dw-tag ${f.excluir ? 'fuera' : ''}" title="${f.excluir ? 'No la ve' : 'La ve'}">${f.excluir ? '<i class="bi bi-slash-circle"></i> ' : ''}${txt}</span>`;
        }).join('');
    }

    // ---------- Pintar el bloque ----------
    async function pintar(caja) {
        const tipo = caja.dataset.quienLaVe;
        const o = await opciones();
        caja.classList.add('dw-box');
        const sinTipo = o.disponible && o.websListas && Array.isArray(o.tipos) && !o.tipos.includes(tipo);   // HOT: falta su script
        if (!o.disponible || !o.websListas || sinTipo) {
            caja.innerHTML = `<div class="dw-head"><i class="bi bi-globe2"></i><b>¿Para qué web es?</b></div>
                <div class="dw-aviso"><i class="bi bi-info-circle"></i> ${esc(sinTipo ? 'Esta base todavía no admite elegir web para este tipo de carga (falta correr su script).' : (o.aviso || 'Todavía no disponible.'))} Mientras tanto, la carga es para todas las webs.</div>`;
            caja._dw = { tipo, o, inactivo: true };
            return;
        }
        const limitado = !o.permiso.todas;
        const webs = o.webs.filter(w => w.permitida);
        const grupos = Object.keys(MARCAS).map(m => [m, webs.filter(w => w.marca === m)]).filter(([, l]) => l.length);
        const optWebs = grupos.map(([m, l]) => `<optgroup label="${esc(MARCAS[m])}">${l.map(w =>
            `<option value="${w.id_Web}">${esc(w.nombre)}${w.mercado ? ' · ' + esc(w.mercado) : ''}</option>`).join('')}</optgroup>`).join('');
        const optMerc = o.mercados.map(m => `<option value="${esc(m.codigo)}">${BANDERA[m.codigo] || ''} ${esc(m.nombre)}</option>`).join('');
        const todasWebs = o.webs.map(w => `<option value="${w.id_Web}">${esc(w.nombre)}</option>`).join('');

        caja.innerHTML = `
            <div class="dw-head"><i class="bi bi-globe2"></i><b>¿Para qué web es?</b><span class="dw-actual" data-dw="actual"></span></div>
            ${limitado ? `<div class="dw-nota"><i class="bi bi-person-lock"></i> Tu usuario carga solo para: <b>${webs.map(w => esc(w.nombre)).join(', ') || 'ninguna web (pide que te asignen una)'}</b>.</div>` : `
            <div class="dw-modo">
                <label><input type="radio" name="dw-modo-${tipo}${caja.id}" value="todas" data-dw="todas" checked> Todas las webs</label>
                <label><input type="radio" name="dw-modo-${tipo}${caja.id}" value="elegir" data-dw="elegir"> Elegir webs o mercados</label>
            </div>`}
            <div data-dw="panel" ${limitado ? '' : 'hidden'}>
                <div class="dw-rapidos">${grupos.map(([m]) => `<button type="button" class="ev-btn ghost sm" data-dw-marca="${m}"><i class="bi bi-plus-lg"></i> Todo ${esc(MARCAS[m])}</button>`).join('')}</div>
                <div class="ui-f"><label>Webs <em>las que sí la ven</em></label><select multiple data-dw="webs">${optWebs}</select></div>
                ${limitado ? '' : `
                <div class="ui-f"><label>Mercados <em>todas las webs de ese país</em></label><select multiple data-dw="mercados">${optMerc}</select></div>
                <details class="dw-mas"><summary>Excluir alguna web o mercado</summary>
                    <div class="ui-row r2">
                        <div class="ui-f"><label>No la ven estas webs</label><select multiple data-dw="xwebs">${todasWebs}</select></div>
                        <div class="ui-f"><label>No la ven estos mercados</label><select multiple data-dw="xmercados">${optMerc}</select></div>
                    </div>
                </details>`}
            </div>
            <div class="dw-ayuda">${limitado   /* CAMBIO 150: el usuario limitado no puede cargar «para todas» */
                ? 'Solo puedes cargar para tus webs: si no eliges ninguna, la carga queda para todas tus webs. Las demás webs no la ven.'
                : 'Sin marcar nada la ven todas las webs. La web manda sobre el mercado. Para otro precio en un mercado, duplica la carga y elige su web.'}</div>
            <div class="dw-bloqueo" data-dw="bloqueo" hidden></div>`;

        const st = caja._dw = { tipo, o, limitado, cambiado: false, id: null };
        const q = n => caja.querySelector(`[data-dw="${n}"]`);
        const marcar = () => { st.cambiado = true; actual(); };
        caja.addEventListener('change', e => { if (e.target.closest('[data-dw]')) { if (e.target.dataset.dw === 'todas' || e.target.dataset.dw === 'elegir') q('panel').hidden = !q('elegir').checked; marcar(); } });
        caja.addEventListener('click', e => {
            const b = e.target.closest('[data-dw-marca]'); if (!b) return;
            const ids = new Set(webs.filter(w => w.marca === b.dataset.dwMarca).map(w => String(w.id_Web)));
            [...q('webs').options].forEach(op => { if (ids.has(op.value)) op.selected = true; });
            q('webs').dispatchEvent(new Event('change', { bubbles: true }));
        });
        function actual() {
            const v = valor(caja);
            const sel = !v || (!v.webs.length && !v.mercados.length && !v.excluirWebs.length && !v.excluirMercados.length);
            q('actual').innerHTML = sel ? '<span class="dw-tag todas">Todas las webs</span>'
                : `<span class="dw-tag">${v.webs.length + v.mercados.length} elegida(s)</span>${v.excluirWebs.length + v.excluirMercados.length ? `<span class="dw-tag fuera">${v.excluirWebs.length + v.excluirMercados.length} excluida(s)</span>` : ''}`;
        }
        st.actual = actual;
        reiniciar(caja);
    }

    const sel = (caja, n) => caja.querySelector(`[data-dw="${n}"]`);
    const leer = s => s ? [...s.selectedOptions].map(o => o.value) : [];
    function poner(s, valores) {
        if (!s) return;
        const set = new Set(valores.map(String));
        [...s.options].forEach(op => op.selected = set.has(op.value));
        s.dispatchEvent(new Event('change', { bubbles: false }));
    }

    /** Estado inicial: nueva carga (todas / las webs del usuario) o lo que la carga ya tiene. */
    function reiniciar(caja, filas) {
        const st = caja._dw; if (!st || st.inactivo) return;
        const f = filas || [];
        const incW = f.filter(x => x.id_Web && !x.excluir).map(x => x.id_Web), incM = f.filter(x => x.mercado && !x.excluir).map(x => x.mercado);
        const exW = f.filter(x => x.id_Web && x.excluir).map(x => x.id_Web), exM = f.filter(x => x.mercado && x.excluir).map(x => x.mercado);
        const nueva = !st.id;
        if (st.limitado) {
            const mias = st.o.webs.filter(w => w.permitida).map(w => w.id_Web);
            poner(sel(caja, 'webs'), nueva ? mias : incW);
            // Un usuario limitado no puede cambiar una carga que también es de otras webs (o de todas)
            const ajena = !nueva && (!f.length || f.some(x => x.excluir || !x.id_Web || !mias.includes(x.id_Web)));
            sel(caja, 'bloqueo').hidden = !ajena;
            sel(caja, 'bloqueo').innerHTML = ajena ? `<i class="bi bi-lock"></i> Esta carga es para: ${etiquetasHtml(st.o, f)} Solo un administrador puede cambiarlo.` : '';
            sel(caja, 'panel').hidden = ajena;
        } else {
            const hay = f.length > 0;
            sel(caja, 'todas').checked = !hay; sel(caja, 'elegir').checked = hay; sel(caja, 'panel').hidden = !hay;
            poner(sel(caja, 'webs'), incW); poner(sel(caja, 'mercados'), incM); poner(sel(caja, 'xwebs'), exW); poner(sel(caja, 'xmercados'), exM);
            const mas = caja.querySelector('.dw-mas'); if (mas) mas.open = exW.length + exM.length > 0;
        }
        st.cambiado = false;
        st.actual?.();
    }

    /** Lo que se manda al servidor (propiedad «destinos»). */
    function valor(caja) {
        const st = caja?._dw; if (!st || st.inactivo) return null;
        if (!st.limitado && sel(caja, 'todas').checked)
            return { cambiado: st.cambiado, webs: [], mercados: [], excluirWebs: [], excluirMercados: [] };
        return {
            cambiado: st.cambiado,
            webs: leer(sel(caja, 'webs')).map(Number), mercados: leer(sel(caja, 'mercados')),
            excluirWebs: leer(sel(caja, 'xwebs')).map(Number), excluirMercados: leer(sel(caja, 'xmercados'))
        };
    }

    // data-dw-aparte = otro bloque del mismo tipo en la pantalla (Hoteles › Booking Motor): se lee con valorDe(caja)
    const cajaDe = tipo => document.querySelector(`[data-quien-la-ve="${tipo}"]:not([data-dw-aparte])`);
    const listas = new Map();   // caja → promesa de pintado

    function asegurar(caja) {
        if (!listas.has(caja)) listas.set(caja, pintar(caja));
        return listas.get(caja);
    }

    async function listar(tipo, ids) {   // ids null = todas las cargas de ese tipo que tienen webs
        const lista = ids === null ? null : [...new Set((ids || []).filter(Boolean))];
        if (lista && !lista.length) return {};
        try {
            const r = await fetch(`/DestinosCarga/Listar?tipo=${encodeURIComponent(tipo)}${lista ? '&ids=' + encodeURIComponent(lista.join(',')) : ''}`, { headers: { Accept: 'application/json' }, credentials: 'same-origin' });
            return r.ok ? await r.json() : {};
        } catch { return {}; }
    }

    const EVDestinos = {
        opciones,
        /** Al abrir el editor: id null = carga nueva. */
        async editar(tipo, id) {
            const caja = cajaDe(tipo); if (!caja) return;
            await asegurar(caja);
            if (!caja._dw || caja._dw.inactivo) return;
            caja._dw.id = id || null;
            const filas = id ? ((await listar(tipo, [id]))[String(id)] || []) : [];
            reiniciar(caja, filas);
            pintarDuplicar(caja);
        },
        valorDe: caja => valor(caja),
        valor: tipo => { const c = cajaDe(tipo); return c ? valor(c) : null; },
        listar,
        /** Etiquetas (HTML) de varias cargas: { id: html }. */
        async etiquetas(tipo, ids) {
            const o = await opciones();
            if (!o.disponible) return {};
            const filas = await listar(tipo, ids);
            const r = {};
            (ids || []).forEach(id => r[id] = filas[String(id)] ? etiquetasHtml(o, filas[String(id)]) : '');   // sin webs = todas: no se pinta nada
            return r;
        },
        /** Pone las etiquetas en los elementos [data-dw-id] de un contenedor (listados). */
        async marcar(tipo, raiz = document) {
            const els = [...raiz.querySelectorAll('[data-dw-id]')];
            if (!els.length) return;
            const et = await EVDestinos.etiquetas(tipo, els.map(e => +e.dataset.dwId));
            els.forEach(e => { e.innerHTML = et[e.dataset.dwId] || ''; e.classList.add('dw-tags'); });
        }
    };
    window.EVDestinos = EVDestinos;

    // ---------- Listados: filtro «Web» y etiquetas ----------
    /** La misma regla que Eurovip.fnPortalCargaVisible: gana la fila de la web sobre la del mercado (y a igual nivel, excluir). */
    function visible(filas, idWeb, mercado) {
        if (!filas || !filas.length) return true;
        const e = elegida(filas, idWeb, mercado);
        if (e !== null) return e;
        return !filas.some(f => !f.excluir);
    }
    /** true = la carga se eligió para esa web (o su mercado) · false = se excluyó · null = no la nombra (va por «todas»). */
    function elegida(filas, idWeb, mercado) {
        const m = (filas || []).filter(f => (idWeb && f.id_Web === idWeb) || (mercado && f.mercado === mercado))
            .sort((a, b) => (a.id_Web ? 0 : 1) - (b.id_Web ? 0 : 1) || (b.excluir ? 1 : 0) - (a.excluir ? 1 : 0));
        return m.length ? !m[0].excluir : null;
    }
    /** Opciones del filtro: «Todas» + webs por marca + mercados. Valor «w:5» o «m:ES». */
    function opcionesFiltro(o) {
        const grupos = Object.keys(MARCAS).map(m => [m, o.webs.filter(w => w.marca === m)]).filter(([, l]) => l.length);
        return '<option value="">Todas las webs</option><option value="t:">Sin web elegida (para todas)</option>' +
            grupos.map(([m, l]) => `<optgroup label="${esc(MARCAS[m])}">${l.map(w => `<option value="w:${w.id_Web}">${esc(w.nombre)}</option>`).join('')}</optgroup>`).join('') +
            `<optgroup label="Mercados (todas sus webs)">${o.mercados.map(m => `<option value="m:${esc(m.codigo)}">${BANDERA[m.codigo] || ''} ${esc(m.nombre)}</option>`).join('')}</optgroup>`;
    }
    /** Pinta el <select> del filtro en un contenedor [data-dw-filtro] (solo si «¿Para qué web es?» está disponible). */
    /* Filtro «Web»: al elegir una web o un mercado salen SOLO las cargas elegidas para ella.
       La casilla «+ las de todas las webs» suma las que no eligen web (también se ven en esa web). */
    async function ponerFiltro(caja, alCambiar, tipo) {
        if (!caja) return null;
        const o = await opciones();
        if (!o.disponible || !o.websListas) return null;
        if (tipo && Array.isArray(o.tipos) && !o.tipos.includes(tipo)) return null;   // HOT: falta su script
        caja.innerHTML = `<select class="ui-select" title="Para qué web es">${opcionesFiltro(o)}</select>
            <label class="dw-incl" hidden title="Suma las cargas sin web elegida: también se ven en esa web"><input type="checkbox"> + las de todas las webs</label>`;
        const s = caja.querySelector('select'), lbl = caja.querySelector('.dw-incl'), chk = lbl.querySelector('input');
        const valor = () => s.value + (chk.checked && /^[wm]:/.test(s.value) ? '+' : '');
        const cambio = () => { lbl.hidden = !/^[wm]:/.test(s.value); alCambiar?.(valor()); };
        s.addEventListener('change', cambio);
        chk.addEventListener('change', cambio);
        return { o, select: s, valor };
    }
    const listados = { SRV: [], EXC: [], TRA: [], CRU: [], HOT: [] };

    /**
     * Listado que se filtra en el navegador (Excursiones, Traslados, Cruceros):
     *   const dw = EVDestinos.listado('EXC', { filtro: $('#exWeb'), alCambiar: pintar });
     *   … .filter(x => dw.pasa(x.id_Excursion)) … ${dw.etiqueta(x.id_Excursion)}
     * Se refresca solo después de guardar, duplicar o eliminar en esa pantalla.
     */
    EVDestinos.listado = function (tipo, { filtro, alCambiar } = {}) {
        const st = { mapa: {}, valor: '', o: null, listo: false };
        const api = {
            pasa(id) {
                if (!st.listo || !st.valor) return true;
                const filas = st.mapa[id];
                if (st.valor === 't:') return !filas || !filas.length;            // sin web elegida = para todas
                const conTodas = st.valor.endsWith('+'), n = st.valor.slice(2).replace('+', '');
                const w = st.valor[0] === 'w' ? st.o.webs.find(x => x.id_Web === +n) : null;
                const idWeb = w ? +n : null, mercado = w ? (w.mercado || null) : n;
                const e = elegida(filas, idWeb, mercado);
                if (e !== null) return e;                                         // la nombra: elegida o excluida
                return conTodas && visible(filas, idWeb, mercado);                // no la nombra: solo con la casilla
            },
            etiqueta(id) { return st.listo && st.mapa[id] ? `<span class="dw-tags">${etiquetasHtml(st.o, st.mapa[id])}</span>` : ''; },
            /** Etiquetas de un grupo de cargas (las salidas de un circuito): sus webs, sin repetir, y «Todas» si alguna no elige web. */
            etiquetaGrupo(ids) {
                if (!st.listo || !ids.length) return '';
                const webs = new Map(); let todas = false;
                ids.forEach(id => {
                    const incl = (st.mapa[id] || []).filter(x => !x.excluir);
                    if (!incl.length) { todas = true; return; }
                    incl.forEach(x => webs.set(x.id_Web ? 'w' + x.id_Web : 'm' + x.mercado, x));
                });
                return `<span class="dw-tags">${[...webs.values()].map(x => etiquetasHtml(st.o, [x])).join('')}${todas ? etiquetasHtml(st.o, []) : ''}</span>`;
            },
            get activo() { return !!st.valor; },
            async refrescar() {
                const o = await opciones();
                if (!o.disponible) return;
                st.o = o;
                st.mapa = await listar(tipo, null).catch(() => ({}));
                st.listo = true;
                alCambiar?.();
            }
        };
        listados[tipo].push(api);
        ponerFiltro(filtro, v => { st.valor = v; alCambiar?.(); }, tipo);
        api.refrescar();
        return api;
    };

    /**
     * Listado de grupos (Circuitos: un circuito tiene varias salidas y cada salida dice para qué web es):
     *   const dw = EVDestinos.listadoGrupo('SRV', { filtro: $('#cxWeb'), alCambiar: pintar });
     *   … .filter(c => dw.pasa(c.servicios)) … ${dw.etiqueta(c.servicios)}      (servicios = ids de sus salidas)
     * Pasa si ALGUNA de sus salidas pasa el filtro; un grupo sin salidas solo sale con «Todas las webs».
     */
    EVDestinos.listadoGrupo = function (tipo, opciones = {}) {
        const api = EVDestinos.listado(tipo, opciones);
        const ids = v => (Array.isArray(v) ? v : String(v ?? '').split(',')).map(Number).filter(Boolean);
        return {
            pasa: v => { if (!api.activo) return true; const l = ids(v); return l.length > 0 && l.some(id => api.pasa(id)); },
            etiqueta: v => api.etiquetaGrupo(ids(v)),
            get activo() { return api.activo; },
            refrescar: () => api.refrescar()
        };
    };

    /** Listado paginado en el servidor (Consultar ofertas): pone el filtro y devuelve su valor para la búsqueda. */
    EVDestinos.filtroServidor = async function (caja, alCambiar, tipo) {
        const r = await ponerFiltro(caja, alCambiar, tipo);
        return () => r?.valor() || null;
    };

    /**
     * Selector «¿Para qué web es la copia?» (Duplicar de Consultar ofertas). Pinta en la caja (si está disponible) y devuelve
     * una función que da { ParaWeb, ParaMercado } (vacío = la copia es para las mismas webs que la original).
     */
    EVDestinos.selectorCopia = async function (caja) {
        const o = await opciones();
        if (!caja || !o.disponible || !o.websListas) { if (caja) caja.closest('[data-dw-sec]')?.setAttribute('hidden', ''); return () => ({}); }
        const webs = o.webs.filter(w => w.permitida), limitado = !o.permiso.todas;
        caja.innerHTML = `<div class="ui-f"><label>La copia es para</label><select data-dw-copia>
                <option value="">Las mismas webs que la original</option>
                <optgroup label="Solo esta web (la original deja de verse allí)">${webs.map(w => `<option value="w:${w.id_Web}">${esc(w.nombre)}</option>`).join('')}</optgroup>
                ${limitado ? '' : `<optgroup label="Solo este mercado (todas sus webs)">${o.mercados.map(m => `<option value="m:${esc(m.codigo)}">${BANDERA[m.codigo] || ''} ${esc(m.nombre)}</option>`).join('')}</optgroup>`}
            </select></div>
            <div class="dw-ayuda">Para otro precio en un sitio: la copia queda solo para esa web o mercado y la original deja de verse allí, así nadie ve las dos.</div>`;
        return () => {
            const v = caja.querySelector('[data-dw-copia]')?.value || '';
            return !v ? {} : v[0] === 'w' ? { ParaWeb: +v.slice(2) } : { ParaMercado: v.slice(2) };
        };
    };

    // ---------- «Duplicar para otra web o mercado» (dentro del bloque, al editar) ----------
    const DUPLICAR = { EXC: '/Excursiones/Duplicar', TRA: '/Traslados/Duplicar', CRU: '/Cruceros/Duplicar' };
    function pintarDuplicar(caja) {
        const st = caja._dw;
        let d = caja.querySelector('[data-dw="dup"]');
        if (!DUPLICAR[st.tipo] || !st.id) { if (d) d.hidden = true; return; }
        if (!d) {
            d = document.createElement('div');
            d.className = 'dw-dup'; d.dataset.dw = 'dup';
            caja.appendChild(d);
        }
        d.hidden = false;
        const webs = st.o.webs.filter(w => w.permitida);
        d.innerHTML = `<details><summary><i class="bi bi-copy"></i> Duplicar para otra web o mercado <small>(otro precio en ese sitio)</small></summary>
            <div class="dw-dup-c">
                <div class="ui-f"><label>La copia será solo para</label><select data-dw-dup>
                    <option value="">— elige —</option>
                    <optgroup label="Webs">${webs.map(w => `<option value="w:${w.id_Web}">${esc(w.nombre)}</option>`).join('')}</optgroup>
                    ${st.limitado ? '' : `<optgroup label="Mercados (todas sus webs)">${st.o.mercados.map(m => `<option value="m:${esc(m.codigo)}">${BANDERA[m.codigo] || ''} ${esc(m.nombre)}</option>`).join('')}</optgroup>`}
                </select></div>
                <div class="dw-ayuda">Se crea una copia solo para ese sitio y la original deja de verse allí: así nadie ve las dos. Luego cámbiale el precio a la copia.</div>
                <button type="button" class="ev-btn sm" data-dw-dup-ok><i class="bi bi-copy"></i> Crear la copia</button>
            </div></details>`;
        d.querySelector('[data-dw-dup-ok]').onclick = async e => {
            const v = d.querySelector('[data-dw-dup]').value;
            if (!v) { window.EV?.toast?.('Elige la web o el mercado de la copia.', 'err'); return; }
            const b = e.currentTarget; b.disabled = true;
            try {
                const q = v[0] === 'w' ? `&paraWeb=${encodeURIComponent(v.slice(2))}` : `&paraMercado=${encodeURIComponent(v.slice(2))}`;
                const r = await EV.post(`${DUPLICAR[st.tipo]}?id=${st.id}${q}`, {});
                // La pantalla se recarga para enseñar la copia; el mensaje se ve al volver
                try { sessionStorage.setItem('dw-aviso', r.mensaje || 'Copia creada.'); } catch { /* sin sessionStorage */ }
                location.reload();
            } catch (err) { window.EV?.toast?.(err.message, 'err'); b.disabled = false; }
        };
    }

    // ---------- Añadir «destinos» a los guardados ----------
    function tipoDeUrl(url) {
        try { return RUTAS[new URL(url, location.origin).pathname.toLowerCase().replace(/\/+$/, '')] || null; } catch { return null; }
    }
    function conDestinos(url, body) {
        const tipo = tipoDeUrl(url);
        if (!tipo || !body || typeof body !== 'object' || body instanceof FormData || Array.isArray(body)) return body;
        const caja = cajaDe(tipo);
        const v = caja ? valor(caja) : null;
        return v ? { ...body, destinos: v } : body;
    }
    const CAMBIAN = [[/^\/excursiones\/(guardar|duplicar|eliminar)/, 'EXC'], [/^\/traslados\/(guardar|duplicar|eliminar)/, 'TRA'], [/^\/cruceros\/(guardar|duplicar|eliminar)/, 'CRU']];
    function refrescarListados(url) {
        let p = ''; try { p = new URL(url, location.origin).pathname.toLowerCase(); } catch { return; }
        const t = (CAMBIAN.find(([re]) => re.test(p)) || [])[1];
        if (t) setTimeout(() => listados[t].forEach(l => l.refrescar()), 300);   // después de que la pantalla vuelva a pintar
    }
    function enganchar() {
        try { const a = sessionStorage.getItem('dw-aviso'); if (a) { sessionStorage.removeItem('dw-aviso'); setTimeout(() => window.EV?.toast?.(a, a.includes('⚠') ? 'err' : 'ok'), 400); } } catch { /* sin sessionStorage */ }
        if (window.EV?.post && !EV.post.__dw) {
            const orig = EV.post;
            EV.post = (url, body) => { const p = orig(url, conDestinos(url, body)); p.then(() => refrescarListados(url), () => { }); return p; };
            EV.post.__dw = true;
        }
        if (window.EVProgreso?.conServidor && !EVProgreso.conServidor.__dw) {
            const orig = EVProgreso.conServidor;
            EVProgreso.conServidor = (url, body, opts) => orig(url, conDestinos(url, body), opts);
            EVProgreso.conServidor.__dw = true;
        }
        document.querySelectorAll('[data-quien-la-ve]').forEach(asegurar);
    }
    if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', enganchar); else enganchar();
})();
