// Enregistrement vidéo de la vue 3D dans la version navigateur (WebGL), appelé par ControlesLecture.
// Utilise l'enregistreur intégré aux navigateurs (MediaRecorder) sur l'image du jeu (canvas) :
// MP4 (H.264) quand le navigateur sait l'écrire (Chrome, Edge, Safari récents), sinon WebM (Firefox).
// À la fin, le fichier est téléchargé par le navigateur, comme un téléchargement ordinaire.
mergeInto(LibraryManager.library, {

  // 0 : enregistrement impossible ; 1 : MP4 ; 2 : WebM
  TC_VideoFormat: function () {
    if (typeof MediaRecorder === "undefined") return 0;
    var c = Module.canvas || document.querySelector("canvas");
    if (!c || !c.captureStream) return 0;
    var mp4 = ["video/mp4;codecs=avc1.640028", "video/mp4;codecs=avc1.42E01E", "video/mp4;codecs=avc1", "video/mp4"];
    for (var i = 0; i < mp4.length; i++) if (MediaRecorder.isTypeSupported(mp4[i])) return 1;
    var webm = ["video/webm;codecs=vp9", "video/webm;codecs=vp8", "video/webm"];
    for (var j = 0; j < webm.length; j++) if (MediaRecorder.isTypeSupported(webm[j])) return 2;
    return 0;
  },

  // Démarre l'enregistrement ; renvoie 1 si c'est parti
  TC_VideoDebut: function (fps) {
    try {
      var c = Module.canvas || document.querySelector("canvas");
      var types = ["video/mp4;codecs=avc1.640028", "video/mp4;codecs=avc1.42E01E", "video/mp4;codecs=avc1", "video/mp4",
                   "video/webm;codecs=vp9", "video/webm;codecs=vp8", "video/webm"];
      var type = "";
      for (var i = 0; i < types.length; i++) if (MediaRecorder.isTypeSupported(types[i])) { type = types[i]; break; }
      if (!type) return 0;
      var flux = c.captureStream(fps);
      var rec = new MediaRecorder(flux, { mimeType: type, videoBitsPerSecond: 10000000 });
      window.tcVideo = { rec: rec, morceaux: [], type: type };
      rec.ondataavailable = function (e) { if (e.data && e.data.size > 0) window.tcVideo.morceaux.push(e.data); };
      rec.start(500);
      return 1;
    } catch (e) {
      console.error("[Vidéo] " + e);
      return 0;
    }
  },

  // Arrête l'enregistrement et télécharge le fichier « nom.mp4 » (ou « nom.webm »)
  TC_VideoFin: function (nomPtr) {
    var nom = UTF8ToString(nomPtr);
    var v = window.tcVideo;
    if (!v || !v.rec) return;
    v.rec.onstop = function () {
      var mime = v.rec.mimeType || v.type;
      var ext = mime.indexOf("mp4") >= 0 ? ".mp4" : ".webm";
      var blob = new Blob(v.morceaux, { type: mime.split(";")[0] });
      var url = URL.createObjectURL(blob);
      var a = document.createElement("a");
      a.href = url;
      a.download = nom + ext;
      document.body.appendChild(a);
      a.click();
      document.body.removeChild(a);
      setTimeout(function () { URL.revokeObjectURL(url); }, 60000);
      window.tcVideo = null;
    };
    v.rec.stop();
  }
});
