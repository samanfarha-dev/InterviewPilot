// Voice input (speech-to-text) and read-aloud (text-to-speech) using the browser's
// built-in Web Speech API. Speech-to-text works in Chrome and Edge; it is free and
// needs no key, but the browser sends audio to its own speech service.

const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;

let recognition = null;
let dotnet = null;
let wanted = false; // true while the user wants to keep listening

export function isSupported() {
    return !!Recognition;
}

export function canSpeak() {
    return "speechSynthesis" in window;
}

export function start(dotnetRef, lang) {
    if (!Recognition) return false;
    stop();
    dotnet = dotnetRef;
    wanted = true;

    recognition = new Recognition();
    recognition.lang = lang || "en-IN";
    recognition.continuous = true;
    recognition.interimResults = true;

    recognition.onresult = (event) => {
        let interim = "";
        for (let i = event.resultIndex; i < event.results.length; i++) {
            const result = event.results[i];
            const text = result[0].transcript;
            if (result.isFinal) {
                dotnet?.invokeMethodAsync("OnFinal", text.trim());
            } else {
                interim += text;
            }
        }
        dotnet?.invokeMethodAsync("OnInterim", interim);
    };

    recognition.onerror = (event) => {
        // "no-speech" just means a pause; the onend handler restarts listening.
        if (event.error === "no-speech" || event.error === "aborted") return;
        wanted = false;
        dotnet?.invokeMethodAsync("OnError", event.error);
    };

    // Chrome stops after a pause in speech. Restart until the user presses Stop.
    recognition.onend = () => {
        if (wanted) {
            try { recognition.start(); return; } catch { /* fall through */ }
        }
        dotnet?.invokeMethodAsync("OnStopped");
    };

    recognition.start();
    return true;
}

export function stop() {
    wanted = false;
    if (recognition) {
        recognition.onresult = null;
        try { recognition.stop(); } catch { /* already stopped */ }
        recognition = null;
    }
}

export function speak(text, lang) {
    if (!canSpeak()) return;
    window.speechSynthesis.cancel();
    const utterance = new SpeechSynthesisUtterance(text);
    utterance.lang = lang || "en-IN";
    utterance.rate = 0.95;
    window.speechSynthesis.speak(utterance);
}

export function stopSpeaking() {
    if (canSpeak()) window.speechSynthesis.cancel();
}
