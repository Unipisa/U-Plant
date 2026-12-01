// Runs against the real browser DOM and bundled DYMO XML/parameter implementation.
(async function () {
    const results = document.getElementById('test-results');
    let passed = 0;
    function check(condition, name) {
        if (!condition) throw new Error(name);
        passed++;
    }
    async function until(predicate) {
        for (let attempt = 0; attempt < 100; attempt++) {
            if (predicate()) return;
            await new Promise(resolve => setTimeout(resolve, 10));
        }
        throw new Error('Timed out waiting for UI');
    }
    try {
        await until(() => window.UPlantDymo);
        const api = window.UPlantDymo;
        const data = {
            labelName: "Quercus 'Étoile' & <robur>", labelIpen: 'IT-0-PI-123', labelProgressivo: '0123',
            labelUrl: 'https://plants.example/unipi/Individui/Details/11111111-1111-1111-1111-111111111111'
        };
        const xml = api.buildLabelXml(window.testTemplate, data);
        const doc = new DOMParser().parseFromString(xml, 'application/xml');
        const original = new DOMParser().parseFromString(window.testTemplate, 'application/xml');
        const textObject = Array.from(doc.querySelectorAll('TextObject')).find(object => object.querySelector('Name').textContent === 'TextObject1');
        const textFields = textObject.querySelectorAll('FormattedText Text');
        check(!doc.querySelector('parsererror'), 'Special characters produce valid XML');
        check(textFields[0].textContent === data.labelName && textFields[1].textContent === data.labelIpen && textFields[2].textContent === data.labelProgressivo,
            'Manual template receives name, IPEN and individual number without changing their order');
        check(!doc.querySelector('robur'), 'Text cannot inject XML elements');
        const longName = "Quercus robur subsp. broteroana 'Fastigiata'";
        const longDoc = new DOMParser().parseFromString(api.buildLabelXml(window.testTemplate, { ...data, labelName: longName }), 'application/xml');
        check(Array.from(longDoc.querySelectorAll('Text')).some(field => field.textContent === longName), 'Long names are preserved in full');
        const qr = doc.querySelector('QRCodeObject');
        check(qr.querySelector('Size').textContent === 'AutoFit', 'User-verified QR AutoFit is preserved');
        check(qr.querySelector('DataString').textContent === data.labelUrl && qr.querySelector('TextDataHolder Value').textContent === data.labelUrl,
            'Both native QR data representations contain the exact individual URL');
        check(!doc.querySelector('ImageObject'), 'QR remains native to DYMO');
        check(doc.querySelector('HasFixedLength').textContent === 'False' && doc.querySelector('FixedLengthValue').textContent === '0', 'Automatic tape length is preserved');
        check(Array.from(textObject.querySelectorAll('FontSize')).every(font => font.textContent === '12') &&
            Array.from(textObject.querySelectorAll('IsBold')).every(bold => bold.textContent === 'True'), 'Manual 12-point bold typography is preserved');
        check(textObject.querySelector('FitMode').textContent === 'None', 'Text fitting is unchanged from the user template');
        const positions = Array.from(doc.querySelectorAll('ObjectLayout > DYMOPoint')).map(point => point.outerHTML);
        const originalPositions = Array.from(original.querySelectorAll('ObjectLayout > DYMOPoint')).map(point => point.outerHTML);
        check(JSON.stringify(positions) === JSON.stringify(originalPositions), 'Every object keeps the manual template position');
        check(qr.querySelector('ObjectLayout').outerHTML === original.querySelector('QRCodeObject ObjectLayout').outerHTML, 'QR keeps the user-verified geometry');
        const shortDoc = new DOMParser().parseFromString(api.buildLabelXml(window.testTemplate, { ...data, labelName: 'Hypericum elodes', labelIpen: 'IT-0-PI-2023-0330' }), 'application/xml');
        check(shortDoc.querySelector('DYMORect').outerHTML === original.querySelector('DYMORect').outerHTML, 'The verified example keeps its original tape dimensions');
        check(Number(longDoc.querySelector('DYMORect Size Width').textContent) > Number(shortDoc.querySelector('DYMORect Size Width').textContent),
            'Long names extend automatic tape length while retaining large fonts');
        check(doc.querySelector('LabelName').textContent === '24X7-TAPE BLACK/WHITE', 'The selected template uses 24 mm tape');
        check(api.compatiblePrinters(window.testPrinters).length === 2, 'Connected 450 and 640 printers are both selectable');
        for (const invalid of ['', '0', '-1', '1.5', '21', 'abc']) {
            let rejected = false;
            try { api.copies(invalid); } catch { rejected = true; }
            check(rejected, 'Invalid copies rejected: ' + invalid);
        }
        check(api.copies('2') === 2, 'Valid copy count accepted');
        let unsafeRejected = false;
        try { api.buildLabelXml(window.testTemplate, { ...data, labelUrl: 'javascript:alert(1)' }); } catch { unsafeRejected = true; }
        check(unsafeRejected, 'Unsafe QR protocols rejected');
        const label = window.dymo.label.framework.openLabelXml(xml);
        check(label.isDCDLabel() && label.getObjectNames().includes(qr.querySelector('Name').textContent), 'Bundled DYMO SDK accepts the native template');

        const trigger = document.createElement('button');
        trigger.dataset.uplantLabel = '';
        Object.assign(trigger.dataset, data);
        const table = document.createElement('table');
        const actionCell = table.insertRow().insertCell();
        actionCell.appendChild(trigger);
        document.body.appendChild(table);
        const initialActionWidth = actionCell.getBoundingClientRect().width;
        const print = document.getElementById('dymo-label-print');
        trigger.click();
        await until(() => !print.disabled);
        check(window.testModalCalls.includes('show'), 'Missing configuration defaults to the popup');
        check(window.testPrintCalls.length === 0, 'Opening preview does not print');
        check(!document.getElementById('dymo-label-preview').hidden, 'Preview is visible before printing');
        document.getElementById('dymo-label-copies').value = '2';
        print.click(); print.click();
        await until(() => window.testPrintCalls.length === 1 && !print.disabled);
        const job = window.testPrintCalls[0];
        check(job.printer === '640CB USB', 'Correct printer selected');
        check(job.params.includes('<Copies>2</Copies>') && job.params.includes('<CutMode>AutoCut</CutMode>'), 'Tape copies and automatic cut passed to DYMO');
        check(job.params.includes('<Alignment>Left</Alignment>'), 'Tape printing explicitly aligns content to the left');
        check(window.testPrintCalls.length === 1, 'Double clicks do not duplicate jobs');
        check(document.getElementById('dymo-print-feedback').classList.contains('alert-success') && window.testModalCalls.includes('hide'),
            'Popup printing closes the dialog and reports success in the page alert');
        check(job.xml.includes('&amp;') && job.xml.includes('&lt;robur&gt;'), 'Printing uses the escaped preview XML');
        window.testPrinters = [];
        document.getElementById('dymo-label-refresh').click();
        await until(() => document.getElementById('dymo-label-status').textContent.includes('Nessuna DYMO'));
        check(print.disabled && document.getElementById('dymo-label-preview').hidden, 'Disconnect clears the preview and disables printing');
        const modal = document.getElementById('dymo-label-modal');
        const firstPrinter = { name: '640CB USB', modelName: 'DYMO LabelManager Executive 640', printerType: 'TapePrinter', isConnected: true, isAutoCutSupported: true };
        window.testPrinters = [firstPrinter];
        modal.dataset.showDialog = 'false';
        document.getElementById('dymo-label-copies').value = '9';
        const dialogsBefore = window.testModalCalls.length;
        const previewsBefore = window.testRenderCalls;
        const jobsBefore = window.testPrintCalls.length;
        trigger.click(); trigger.click();
        await until(() => window.testPrintCalls.length === jobsBefore + 1 && !trigger.disabled);
        check(window.testPrintCalls[jobsBefore].params.includes('<Copies>1</Copies>'), 'Direct printing always submits exactly one copy');
        check(window.testModalCalls.length === dialogsBefore && window.testRenderCalls === previewsBefore, 'Direct printing skips popup and preview');
        check(window.testPrintCalls.length === jobsBefore + 1, 'Direct double clicks cannot duplicate a print');
        const feedback = document.getElementById('dymo-print-feedback');
        check(!feedback.hidden && feedback.classList.contains('alert-success') && feedback.textContent.includes('Etichetta inviata'), 'Direct printing reports success in the page alert');
        check(!trigger.nextElementSibling?.textContent.includes('Etichetta inviata'), 'Printing feedback does not add text beside the table button');
        check(actionCell.getBoundingClientRect().width === initialActionWidth, 'Success messages do not widen the actions column');

        const secondPrinter = { ...firstPrinter, name: '640CB second' };
        window.testPrinters = [firstPrinter, secondPrinter];
        const ambiguousJobs = window.testPrintCalls.length;
        trigger.click();
        await until(() => !trigger.disabled && feedback.textContent.includes('più stampanti'));
        check(feedback.classList.contains('alert-danger') && feedback.getAttribute('role') === 'alert', 'Direct errors use the red accessible page alert');
        check(actionCell.getBoundingClientRect().width === initialActionWidth, 'Error messages do not widen the actions column');
        check(window.testPrintCalls.length === ambiguousJobs, 'Ambiguous direct printer selection never sends a job');
        modal.dataset.printerName = secondPrinter.name;
        trigger.click();
        await until(() => window.testPrintCalls.length === ambiguousJobs + 1 && !trigger.disabled);
        check(window.testPrintCalls[ambiguousJobs].printer === secondPrinter.name, 'Direct printing uses the explicitly configured printer');

        modal.dataset.printerName = 'disconnected printer';
        const unavailableJobs = window.testPrintCalls.length;
        trigger.click();
        await until(() => !trigger.disabled && feedback.textContent.includes('non è connessa'));
        check(window.testPrintCalls.length === unavailableJobs, 'Unavailable configured printers do not fall back to another device');
        modal.dataset.printerName = secondPrinter.name;
        window.testPrintFailure = true;
        trigger.click();
        await until(() => !trigger.disabled && feedback.textContent.includes('Stampa non confermata'));
        check(window.testPrintCalls.length === unavailableJobs + 1, 'A failed direct submission is not retried automatically');
        window.testPrintFailure = false;
        const writer = { name: 'DYMO LabelWriter 450 Turbo', modelName: 'DYMO LabelWriter 450 Turbo', printerType: 'LabelWriterPrinter', isConnected: true };
        window.testPrinters = [firstPrinter, writer];
        modal.dataset.printerName = writer.name;
        modal.dataset.showDialog = 'true';
        document.getElementById('dymo-label-printer').replaceChildren();
        trigger.click();
        await until(() => !print.disabled && window.testLastRenderedXml.includes('DieCutLabel'));
        check(document.getElementById('dymo-label-printer').value === writer.name, 'Configured default 450 is preselected in the popup');
        const legacyDoc = new DOMParser().parseFromString(window.testLastRenderedXml, 'application/xml');
        const legacyOriginal = new DOMParser().parseFromString(window.testLegacyTemplate, 'application/xml');
        check(legacyDoc.querySelector('PaperName').textContent === '11352 Return Address Int', 'Selecting 450 loads the old 11352 template');
        check(legacyDoc.querySelector('BarcodeObject Text').textContent === data.labelUrl, 'Legacy QR receives the individual URL');
        check(Array.from(legacyDoc.querySelectorAll('TextObject String')).some(field => field.textContent.replace(/\s+/g, ' ') === data.labelName), 'Legacy text receives special characters safely');
        check(legacyDoc.querySelector('DrawCommands').outerHTML === legacyOriginal.querySelector('DrawCommands').outerHTML &&
            JSON.stringify(Array.from(legacyDoc.querySelectorAll('Bounds')).map(bounds => bounds.outerHTML)) ===
            JSON.stringify(Array.from(legacyOriginal.querySelectorAll('Bounds')).map(bounds => bounds.outerHTML)), 'Old label size and object positions are preserved');
        const legacyJobs = window.testPrintCalls.length;
        document.getElementById('dymo-label-copies').value = '3';
        print.click();
        await until(() => window.testPrintCalls.length === legacyJobs + 1 && !print.disabled);
        check(window.testPrintCalls[legacyJobs].params.startsWith('<LabelWriterPrintParams') && window.testPrintCalls[legacyJobs].params.includes('<Copies>3</Copies>'), '450 uses LabelWriter print parameters and popup copy count');
        const selector = document.getElementById('dymo-label-printer');
        selector.value = firstPrinter.name;
        selector.dispatchEvent(new Event('change'));
        await until(() => !print.disabled && window.testLastRenderedXml.includes('GrowingDynamicLayoutManager'));
        check(document.getElementById('dymo-label-format').textContent.includes('24 mm'), 'Switching back to 640 restores the tape template and description');
        modal.dataset.showDialog = 'false';
        const directLegacyJobs = window.testPrintCalls.length;
        trigger.click();
        await until(() => window.testPrintCalls.length === directLegacyJobs + 1 && !trigger.disabled);
        check(window.testPrintCalls[directLegacyJobs].printer === writer.name && window.testPrintCalls[directLegacyJobs].params.startsWith('<LabelWriterPrintParams') &&
            window.testPrintCalls[directLegacyJobs].params.includes('<Copies>1</Copies>'), 'Configured direct 450 prints one copy with the matching template');
        results.textContent = 'PASS ' + passed + ' checks';
    } catch (error) {
        results.textContent = 'FAIL ' + error.message;
    }
})();
