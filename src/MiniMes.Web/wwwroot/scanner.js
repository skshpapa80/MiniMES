// 휴대폰 카메라로 QR 을 읽는다 (EP21). 영상은 이 기기 밖으로 나가지 않고, 읽은 글자만 서버로 보낸다.
import './lib/jsqr/jsQR.js';

const SIZES = [480, 320];   // 해독할 그림의 크기. 큰 것은 멀리 있는 라벨, 작은 것은 어둡고 거친 영상에 강해서 번갈아 쓴다
const PAUSE = 80;           // 한 번 읽고 쉬는 시간 (ms)
const GONE = 1500;          // 이만큼 안 보여야 같은 라벨을 다시 읽는다 (ms)

let stop = () => { };
export function close() { stop(); }

/** 카메라를 켠다. 성공하면 '', 실패하면 오류 이름을 돌려준다. */
export async function open(video, page) {
    close();
    if (!navigator.mediaDevices?.getUserMedia) return 'InsecureContext';

    let live = true, stream;
    stop = () => {
        live = false;
        stream?.getTracks().forEach(x => x.stop());   // 카메라 표시등도 꺼진다
        video.srcObject = null;
    };
    const ended = () => {   // 사용자가 끄지 않았는데 멈췄다
        if (!live) return;
        stop();
        page.invokeMethodAsync('EndedAsync').catch(() => { });   // 서버와 끊어졌으면 알릴 수 없다
    };
    try {
        stream = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: { facingMode: 'environment', width: { ideal: 1280 }, height: { ideal: 720 } },
        });
        if (!live) { stream.getTracks().forEach(x => x.stop()); return 'Closed'; }   // 허용을 묻는 사이에 닫았다
        stream.getVideoTracks()[0].onended = ended;
        video.srcObject = stream;
        await video.play();
    } catch (e) {
        if (!live) return 'Closed';
        stop();
        return e.name;
    }
    read(video, page, () => live).catch(ended);
    return '';
}

async function read(video, page, isLive) {
    const canvas = document.createElement('canvas');
    canvas.width = canvas.height = Math.max(...SIZES);
    const g = canvas.getContext('2d', { willReadFrequently: true });
    let last = '', seen = 0, turn = 0;

    while (isLive()) {
        const side = Math.min(video.videoWidth, video.videoHeight);   // 화면에 보이는 가운데 정사각형만
        if (side > 0) {
            const size = SIZES[turn++ % SIZES.length];
            g.drawImage(video, (video.videoWidth - side) / 2, (video.videoHeight - side) / 2, side, side, 0, 0, size, size);
            const text = jsQR(g.getImageData(0, 0, size, size).data, size, size, { inversionAttempts: 'dontInvert' })?.data;
            const now = performance.now();
            if (text && (text !== last || now - seen > GONE)) {
                last = text;
                const accepted = await page.invokeMethodAsync('ScannedAsync', text);   // 처리가 끝날 때까지 다음을 읽지 않는다
                if (accepted === null) last = '';                                       // 바빠서 못 받았다. 다시 읽는다
                else navigator.vibrate?.(accepted ? 80 : [80, 80, 80]);
            }
            if (text) seen = performance.now();
        }
        await new Promise(next => setTimeout(next, PAUSE));
    }
}
