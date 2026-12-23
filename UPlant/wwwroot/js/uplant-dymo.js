(function () {
    'use strict';

    const modal = document.getElementById('dymo-label-modal');
    if (!modal) return;
    const printerSelect = document.getElementById('dymo-label-printer');
    const copiesInput = document.getElementById('dymo-label-copies');
    const printButton = document.getElementById('dymo-label-print');
    const refreshButton = document.getElementById('dymo-label-refresh');
    const bluetoothButton = document.getElementById('dymo-label-bluetooth');
    const ticketForm = document.getElementById('dymo-bluetooth-ticket');
    const preview = document.getElementById('dymo-label-preview');
    const image = document.getElementById('dymo-label-image');
    const status = document.getElementById('dymo-label-status');
    let initialization;
    const templates = new Map();
    let availablePrinters = [];
    let pendingData;
    let preparedLabel;
    let preparedPrinter;
    let generation = 0;
    let printing = false;
    const pageFeedback = document.getElementById('dymo-print-feedback');

    function printFeedback(text, type, reveal) {
        if (!pageFeedback) return;
        pageFeedback.className = 'alert alert-' + type;
        pageFeedback.setAttribute('role', type === 'danger' ? 'alert' : 'status');
        pageFeedback.setAttribute('aria-live', type === 'danger' ? 'assertive' : 'polite');
        pageFeedback.textContent = text;
        pageFeedback.hidden = false;
        if (reveal) pageFeedback.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }

    function showDialog() {
        return modal.dataset.showDialog !== 'false';
    }

    async function openBluetoothPrinting(data, count) {
        const format = showDialog() ? null : data.labelFormat || ticketForm.dataset.individualFormat || null;
        const clean = function (value) { return String(value || '').replace(/\s+/g, ' ').trim(); };
        const fields = new FormData(ticketForm);
        fields.set('name', clean(format === 'individual-19' ? data.labelName19 || data.labelName : data.labelName));
        fields.set('ipen', clean(data.labelIpen));
        fields.set('number', clean(data.labelProgressivo));
        if (format !== 'seed-12') {
            const url = new URL(data.labelUrl, document.baseURI);
            if (url.protocol !== 'https:' || url.origin !== window.location.origin || url.username || url.password) {
                throw new Error('Il collegamento dell’etichetta deve appartenere a questo portale HTTPS.');
            }
            fields.set('url', url.href);
        }
        if (format) fields.set('format', format);
        fields.set('copies', String(count));
        const response = await fetch(ticketForm.action, { method: 'POST', body: fields, credentials: 'same-origin',
            headers: { Accept: 'application/json' } });
        if (!response.ok || response.redirected) throw new Error('UPlant non ha autorizzato la stampa Bluetooth.');
        const { ticket } = await response.json();
        if (typeof ticket !== 'string' || !/^[A-Za-z0-9_-]{43}$/.test(ticket)) {
            throw new Error('UPlant ha restituito una richiesta di stampa non valida.');
        }
        window.location.href = 'uplant-dymo://print/' + (format ? 'v3/' : 'v2/') + ticket;
    }

    async function printBluetooth(data, button) {
        if (printing) return;
        printing = true;
        button.disabled = true;
        try {
            await openBluetoothPrinting(data, showDialog() ? copies(copiesInput.value) : 1);
            if (showDialog()) window.jQuery(modal).modal('hide');
            printFeedback('Richiesta di stampa Bluetooth aperta su Windows.', 'info', true);
        } catch (error) {
            const text = error.message || String(error);
            if (showDialog()) message(text, true);
            else printFeedback(text, 'danger', true);
        } finally {
            printing = false;
            button.disabled = false;
        }
    }

    if (ticketForm) {
        document.addEventListener('click', function (event) {
            const button = event.target.closest('[data-uplant-label]');
            if (!button || printing) return;
            event.preventDefault();
            if (!showDialog()) {
                printBluetooth({ ...button.dataset }, button);
                return;
            }
            pendingData = { ...button.dataset };
            copiesInput.value = '1';
            message('');
            window.jQuery(modal).modal('show');
        });
        bluetoothButton.addEventListener('click', function () {
            if (pendingData) printBluetooth(pendingData, bluetoothButton);
        });
        return;
    }

    function selectDirectPrinter(printers) {
        const name = (modal.dataset.printerName || '').trim();
        if (name) {
            const selected = printers.find(function (printer) { return printer.name === name; });
            if (!selected) throw new Error('La stampante configurata «' + name + '» non è connessa.');
            return selected;
        }
        if (printers.length === 1) return printers[0];
        if (!printers.length) throw new Error('Nessuna DYMO 450 o 640CB connessa. Verificare USB e DYMO Connect su questo PC.');
        throw new Error('Sono connesse più stampanti DYMO. Configurare LabelPrinting.PrinterName oppure attivare il popup.');
    }

    function submitLabel(framework, label, printer, count) {
        const params = printer.printerType === 'LabelWriterPrinter' ? framework.createLabelWriterPrintParamsXml({ copies: count }) : framework.createTapePrintParamsXml({
            copies: count,
            alignment: framework.TapeAlignment.Left,
            cutMode: printer.isAutoCutSupported ? framework.TapeCutMode.AutoCut : undefined
        });
        // Never retry or time out a submitted print: its physical outcome may be unknown.
        return label.printAsync(printer.name, params);
    }

    async function printDirect(button, data) {
        printing = true;
        button.disabled = true;
        button.setAttribute('aria-busy', 'true');
        printFeedback('Invio alla stampante…', 'info', false);
        let submitted = false;
        try {
            const framework = await frameworkReady();
            const printers = compatiblePrinters(await timeout(framework.getPrintersAsync()));
            const printer = selectDirectPrinter(printers);
            const label = framework.openLabelXml(buildLabelXml(await loadTemplate(printer), data));
            submitted = true;
            await submitLabel(framework, label, printer, 1);
            printFeedback('Etichetta inviata a DYMO Connect.', 'success', true);
        } catch (error) {
            printFeedback((submitted ? 'Stampa non confermata: verificare la stampante prima di riprovare. ' : '') +
                (error.message || String(error)), 'danger', true);
        } finally {
            printing = false;
            button.disabled = false;
            button.removeAttribute('aria-busy');
        }
    }

    function message(text, error) {
        status.textContent = text;
        status.classList.toggle('text-danger', Boolean(error));
    }

    function timeout(operation) {
        return new Promise(function (resolve, reject) {
            const timer = setTimeout(function () {
                reject(new Error('DYMO Connect non risponde. Verificare che il servizio sia avviato e che il browser possa accedere ai dispositivi locali.'));
            }, 15000);
            Promise.resolve(operation).then(resolve, reject).finally(function () { clearTimeout(timer); });
        });
    }

    function frameworkReady() {
        if (!window.dymo || !window.dymo.label || !window.dymo.label.framework) {
            return Promise.reject(new Error('La libreria DYMO non è stata caricata. Ricaricare la pagina.'));
        }
        if (!initialization) {
            initialization = timeout(new Promise(function (resolve, reject) {
                try { window.dymo.label.framework.init(resolve); } catch (error) { reject(error); }
            })).catch(function (error) { initialization = null; throw error; });
        }
        return initialization.then(function () { return window.dymo.label.framework; });
    }

    function loadTemplate(printer) {
        const path = printer.printerType === 'LabelWriterPrinter' ? modal.dataset.legacyTemplateUrl : modal.dataset.templateUrl;
        if (!path) return Promise.reject(new Error('Il modello per la stampante selezionata non è configurato.'));
        if (!templates.has(path)) {
            const templateUrl = new URL(path, window.location.href);
            templateUrl.searchParams.set('v', modal.dataset.templateVersion || '1');
            const template = fetch(templateUrl.href, { credentials: 'same-origin', cache: 'no-cache' })
                .then(function (response) {
                    if (!response.ok) throw new Error('Impossibile caricare il modello per la stampante selezionata.');
                    return response.text();
                }).catch(function (error) { templates.delete(path); throw error; });
            templates.set(path, template);
        }
        return templates.get(path);
    }

    function buildLabelXml(xml, data) {
        const doc = new DOMParser().parseFromString(xml, 'application/xml');
        if (doc.querySelector('parsererror')) {
            throw new Error('Il modello XML dell’etichetta non è valido.');
        }
        const url = new URL(data.labelUrl, window.location.href);
        if (!/^https?:$/.test(url.protocol)) throw new Error('Il collegamento del QR non è valido.');
        if (doc.documentElement.nodeName === 'DieCutLabel') {
            const values = { nome: data.labelName, ipen: data.labelIpen, progressivo: data.labelProgressivo };
            Object.keys(values).forEach(function (name) {
                const object = Array.from(doc.querySelectorAll('TextObject')).find(function (item) { return item.querySelector('Name')?.textContent === name; });
                const field = object?.querySelector('StyledText Element String');
                if (!field) throw new Error('Nel modello 450 manca il campo ' + name + '.');
                let text = String(values[name] || '');
                const firstSpace = text.indexOf(' ');
                if (name === 'nome' && text.length > 15 && firstSpace > 0) text = text.slice(0, firstSpace) + '\n' + text.slice(firstSpace + 1);
                field.textContent = text;
            });
            const barcode = doc.querySelector('BarcodeObject Text');
            if (!barcode) throw new Error('Nel modello 450 manca il QR.');
            barcode.textContent = url.href;
            return new XMLSerializer().serializeToString(doc);
        }
        if (!doc.querySelector('GrowingDynamicLayoutManager')) throw new Error('Il modello della 640CB non è valido.');
        const fields = Array.from(doc.querySelectorAll('TextObject FormattedText Text'));
        const values = { nome: data.labelName, ipen: data.labelIpen, progressivo: data.labelProgressivo };
        const area = doc.querySelector('DYMOLabel > DYMORect');
        const areaX = Number(area?.querySelector('DYMOPoint X')?.textContent);
        const areaWidth = area?.querySelector('Size Width');
        if (!areaWidth || !Number.isFinite(areaX)) throw new Error('Nel modello manca l’area di stampa.');
        const context = document.createElement('canvas').getContext('2d');
        if (!context) throw new Error('Impossibile misurare il testo dell’etichetta.');
        Object.keys(values).forEach(function (name) {
            const field = fields.find(function (item) { return item.textContent === '{{' + name + '}}'; });
            if (!field) throw new Error('Nel modello manca il campo ' + name + '.');
            field.textContent = String(values[name] || '').replace(/\s+/g, ' ').trim();
            const object = field.closest('TextObject');
            const font = field.parentElement.querySelector('FontInfo');
            const width = object?.querySelector('ObjectLayout Size Width');
            const x = Number(object?.querySelector('ObjectLayout DYMOPoint X')?.textContent);
            const fontSize = Number(font?.querySelector('FontSize')?.textContent);
            if (!width || !(Number(width.textContent) > 0) || !Number.isFinite(x) || !(fontSize > 0)) {
                throw new Error('Le dimensioni del testo nel modello non sono valide.');
            }
            context.font = (font.querySelector('IsItalic')?.textContent === 'True' ? 'italic ' : '') +
                (font.querySelector('IsBold')?.textContent === 'True' ? 'bold ' : '') + fontSize + 'pt "' + font.querySelector('FontName').textContent + '"';
            const requiredWidth = (context.measureText(field.textContent).width + 4) / 96;
            // The user's model uses automatic tape length and fixed 12-point text.
            // Extend the row and tape only when needed, instead of clipping or shrinking it.
            if (requiredWidth > Number(width.textContent)) {
                width.textContent = String(requiredWidth);
                areaWidth.textContent = String(Math.max(Number(areaWidth.textContent), x + requiredWidth - areaX));
            }
        });
        const qrData = doc.querySelector('QRCodeObject Data DataString');
        const qrValue = doc.querySelector('QRCodeObject TextDataHolder Value');
        if (!qrData || !qrValue) throw new Error('Nel modello mancano i dati del QR.');
        // Preserve the user's native AutoFit layout, fonts and automatic tape length.
        qrData.textContent = url.href;
        qrValue.textContent = url.href;
        return new XMLSerializer().serializeToString(doc);
    }
    function compatiblePrinters(printers) {
        return Array.from(printers).filter(function (printer) {
            const model = printer.modelName + ' ' + printer.name;
            return printer.isConnected && ((printer.printerType === 'TapePrinter' && /640/i.test(model)) ||
                (printer.printerType === 'LabelWriterPrinter' && /450/i.test(model)));
        });
    }

    function copies(value) {
        const count = Number(value);
        if (!Number.isInteger(count) || count < 1 || count > 20) throw new Error('Inserire un numero di copie compreso tra 1 e 20.');
        return count;
    }

    function clearPreview() {
        preparedLabel = null;
        preparedPrinter = null;
        printButton.disabled = true;
        preview.hidden = true;
        image.removeAttribute('src');
    }

    async function renderPreview() {
        const request = ++generation;
        clearPreview();
        const printerName = printerSelect.value;
        if (!printerName || !pendingData) return;
        const printer = availablePrinters.find(function (item) { return item.name === printerName; });
        if (!printer) return;
        const format = printer.printerType === 'LabelWriterPrinter' ? 'LabelWriter 450 · etichetta 11352' : 'LabelManager 640CB · nastro D1 da 24 mm · lunghezza automatica';
        document.getElementById('dymo-label-format').textContent = format;
        message('Preparazione dell’anteprima…');
        try {
            const results = await Promise.all([frameworkReady(), loadTemplate(printer)]);
            const framework = results[0];
            const label = framework.openLabelXml(buildLabelXml(results[1], pendingData));
            const png = await timeout(label.renderAsync('', printerName));
            if (request !== generation) return;
            if (!png) throw new Error('DYMO non ha restituito l’anteprima.');
            image.src = 'data:image/png;base64,' + png;
            preview.hidden = false;
            preparedLabel = label;
            preparedPrinter = printerName;
            printButton.disabled = false;
            message(printer.printerType === 'LabelWriterPrinter' ? 'Anteprima pronta. Verificare che siano caricate le etichette 11352.' : 'Anteprima pronta. Verificare che sia inserito il nastro da 24 mm.');
        } catch (error) {
            if (request === generation) message(error.message || String(error), true);
        }
    }

    async function detectPrinters() {
        const request = ++generation;
        clearPreview();
        printerSelect.disabled = true;
        refreshButton.disabled = true;
        const previous = printerSelect.value || (modal.dataset.printerName || '').trim();
        printerSelect.replaceChildren();
        availablePrinters = [];
        message('Ricerca delle stampanti DYMO…');
        try {
            const framework = await frameworkReady();
            const printers = compatiblePrinters(await timeout(framework.getPrintersAsync()));
            if (request !== generation) return;
            if (!printers.length) throw new Error('Nessuna DYMO 450 o 640CB connessa. Collegare la stampante via USB, accenderla e verificare DYMO Connect su questo PC.');
            availablePrinters = printers;
            printers.forEach(function (printer) {
                printerSelect.add(new Option(printer.name, printer.name));
            });
            const preferred = printers.find(function (printer) { return printer.name === previous; }) ||
                printers.find(function (printer) { return printer.printerType === 'TapePrinter'; }) || printers[0];
            printerSelect.value = preferred.name;
            printerSelect.disabled = false;
            refreshButton.disabled = false;
            await renderPreview();
        } catch (error) {
            if (request === generation) message(error.message || String(error), true);
        } finally {
            if (!printing) refreshButton.disabled = false;
        }
    }

    document.addEventListener('click', function (event) {
        const button = event.target.closest('[data-uplant-label]');
        if (!button || printing) return;
        event.preventDefault();
        if (!showDialog()) {
            printDirect(button, { ...button.dataset });
            return;
        }
        pendingData = { ...button.dataset };
        copiesInput.value = '1';
        clearPreview();
        window.jQuery(modal).modal('show');
        detectPrinters();
    });
    printerSelect.addEventListener('change', renderPreview);
    refreshButton.addEventListener('click', detectPrinters);
    window.jQuery(modal).on('hide.bs.modal', function (event) {
        if (printing) { event.preventDefault(); return; }
        ++generation;
        clearPreview();
        pendingData = null;
    });
    printButton.addEventListener('click', async function () {
        if (printing || !preparedLabel || preparedPrinter !== printerSelect.value) return;
        let count;
        try { count = copies(copiesInput.value); } catch (error) { message(error.message, true); return; }
        printing = true;
        printButton.disabled = true;
        refreshButton.disabled = true;
        printerSelect.disabled = true;
        copiesInput.disabled = true;
        message('Invio alla stampante…');
        try {
            const framework = await frameworkReady();
            const printers = compatiblePrinters(await timeout(framework.getPrintersAsync()));
            const selected = printers.find(function (printer) { return printer.name === preparedPrinter; });
            if (!selected) throw new Error('La stampante selezionata non è più connessa.');
            await submitLabel(framework, preparedLabel, selected, count);
            printFeedback('Etichetta inviata a DYMO Connect.', 'success', false);
        } catch (error) {
            printFeedback('Stampa non confermata: ' + (error.message || String(error)) + ' Verificare la stampante prima di riprovare.', 'danger', false);
        } finally {
            printing = false;
            printButton.disabled = false;
            refreshButton.disabled = false;
            printerSelect.disabled = false;
            copiesInput.disabled = false;
            window.jQuery(modal).modal('hide');
            if (pageFeedback) pageFeedback.scrollIntoView({ behavior: 'smooth', block: 'start' });
        }
    });

    window.UPlantDymo = { buildLabelXml: buildLabelXml, compatiblePrinters: compatiblePrinters, copies: copies };
})();
