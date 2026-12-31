window.appHelpers = {
    saveToLocalStorage: function (key, value) {
        localStorage.setItem(key, value);
    },
    loadFromLocalStorage: function (key) {
        return localStorage.getItem(key);
    },
    downloadFileFromBytes: function (fileName, contentType, byteArray) {
        const bytes = new Uint8Array(byteArray);
        const blob = new Blob([bytes], { type: contentType });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    },
    downloadTextFile: function (fileName, contentType, textContent) {
        const blob = new Blob([textContent], { type: contentType });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        document.body.removeChild(a);
        URL.revokeObjectURL(url);
    },
    processReceiptImage: async function (inputId, maxWidth, quality, dotNetHelper) {
        const input = document.getElementById(inputId);
        if (!input || !input.files || input.files.length === 0) {
            return null;
        }
        const file = input.files[0];

        try {
            if (dotNetHelper) {
                await dotNetHelper.invokeMethodAsync('UpdateOcrProgress', '사진 용량 압축 중...');
            }

            const compressedDataUrl = await new Promise((resolve, reject) => {
                const reader = new FileReader();
                reader.onload = function (e) {
                    const img = new Image();
                    img.onload = function () {
                        let width = img.width;
                        let height = img.height;
                        if (width > maxWidth) {
                            height = Math.round((height * maxWidth) / width);
                            width = maxWidth;
                        }
                        const canvas = document.createElement('canvas');
                        canvas.width = width;
                        canvas.height = height;
                        const ctx = canvas.getContext('2d');
                        ctx.fillStyle = '#ffffff';
                        ctx.fillRect(0, 0, width, height);
                        ctx.drawImage(img, 0, 0, width, height);
                        resolve(canvas.toDataURL('image/jpeg', quality));
                    };
                    img.onerror = reject;
                    img.src = e.target.result;
                };
                reader.onerror = reject;
                reader.readAsDataURL(file);
            });

            if (typeof Tesseract === 'undefined') {
                return {
                    compressedDataUrl: compressedDataUrl,
                    rawText: '',
                    error: 'OCR 엔진을 불러오지 못했습니다. 인터넷 연결을 확인해 주세요.'
                };
            }

            if (dotNetHelper) {
                await dotNetHelper.invokeMethodAsync('UpdateOcrProgress', '영수증 글자 읽는 중... (최초 1회는 언어 데이터 다운로드로 5~10초 소요)');
            }

            const result = await Tesseract.recognize(compressedDataUrl, 'kor+eng', {
                logger: function (m) {
                    if (m.status === 'recognizing text' && dotNetHelper) {
                        const pct = Math.round((m.progress || 0) * 100);
                        dotNetHelper.invokeMethodAsync('UpdateOcrProgress', `영수증 글자 읽는 중... (${pct}%)`);
                    }
                }
            });

            return {
                compressedDataUrl: compressedDataUrl,
                rawText: (result && result.data && result.data.text) ? result.data.text : '',
                error: ''
            };
        } catch (err) {
            return {
                compressedDataUrl: '',
                rawText: '',
                error: (err && err.message) ? err.message : '이미지 처리 중 오류가 발생했습니다.'
            };
        } finally {
            input.value = '';
        }
    }
};