// Détecteur de références juridiques françaises (articles de code et arrêts de la Cour de cassation).
// Sans dépendance : utilisable dans une page web, dans Node, ou dans une app Mac via JavaScriptCore.
// detecter(texte, { codeParDefaut: "civ" }) -> [{ type, debut, fin, extrait, ... }]
(function (root) {
  "use strict";

  // Pour ajouter une abréviation : compléter « abr » (sans accents, en minuscules).
  // « c(...) » accepte « code de la X », « C. X », « c X » et « cX ».
  // nu : le code numérote ses articles sans lettre (637), donc « 637 cciv » suffit sans « art. ».
  const c = (x) => "(?:code\\s*(?:de\\s+la\\s+|de\\s+l'\\s*|du\\s+|des\\s+|de\\s+)?|c[\\s.]*)(?:" + x + ")";
  const CODES = [
    { id: "cpc", nom: "Code de procédure civile", nu: true, abr: ["n?cpc", c("proc(?:edure)?[\\s.]*civ(?:ile)?|pr[\\s.]*civ")] },
    { id: "cpp", nom: "Code de procédure pénale", nu: true, abr: ["cpp", c("proc(?:edure)?[\\s.]*pen(?:ale)?|pr[\\s.]*pen")] },
    { id: "cpce", nom: "Code des procédures civiles d'exécution", abr: ["cpce", c("procedures\\s+civiles\\s+d'execution|pr[\\s.]*(?:civ[\\s.]*)?exec|proc[\\s.]*civ[\\s.]*exec")] },
    { id: "civ", nom: "Code civil", nu: true, abr: [c("civil|civ"), "cc", "civil", "civ"] },
    { id: "ccp", nom: "Code de la commande publique", abr: ["ccp", c("commande\\s+publique|com[\\s.]*publ?|cde[\\s.]*publ?")] },
    { id: "com", nom: "Code de commerce", abr: [c("commerce|com"), "com"] },
    { id: "cp", nom: "Code pénal", abr: [c("penal|pen"), "cp", "pen"] },
    { id: "trav", nom: "Code du travail", abr: [c("travail|trav"), "ct", "trav"] },
    { id: "cpi", nom: "Code de la propriété intellectuelle", abr: ["cpi", c("propriete\\s+intellectuelle|propr?[\\s.]*int(?:ell?)?")] },
    { id: "conso", nom: "Code de la consommation", abr: [c("consommation|consom|conso"), "consom", "conso"] },
    // « Cass. » désigne la Cour de cassation : « C. ass. » n'est reconnu qu'avec un point ou une espace.
    { id: "assur", nom: "Code des assurances", abr: [c("assurances?|assur"), "c[\\s.]+ass", "assur"] },
    { id: "mut", nom: "Code de la mutualité", abr: [c("mutualite|mut")] },
    { id: "css", nom: "Code de la sécurité sociale", abr: ["css", c("securite\\s+sociale|sec[\\s.]*soc")] },
    { id: "cmf", nom: "Code monétaire et financier", abr: ["cmf", "comofi", c("monetaire\\s+et\\s+financier|mon(?:et)?[\\s.]*(?:et\\s+)?fin")] },
    { id: "cgi", nom: "Code général des impôts", nu: true, abr: ["cgi", c("general\\s+des\\s+impots")] },
    { id: "lpf", nom: "Livre des procédures fiscales", abr: ["lpf", "livre\\s+des\\s+procedures\\s+fiscales"] },
    { id: "csp", nom: "Code de la santé publique", abr: ["csp", c("sante\\s+publique|sante\\s+publ?|sant[\\s.]*publ?")] },
    { id: "cch", nom: "Code de la construction et de l'habitation", abr: ["cch", c("construction\\s+et\\s+de\\s+l'\\s*habitation|constr")] },
    { id: "urb", nom: "Code de l'urbanisme", abr: [c("urbanisme|urba?")] },
    { id: "env", nom: "Code de l'environnement", abr: [c("environnement|environ|envir|env")] },
    { id: "route", nom: "Code de la route", abr: [c("route")] },
    { id: "cja", nom: "Code de justice administrative", abr: ["cja", c("justice\\s+administrative|just[\\s.]*adm")] },
    { id: "coj", nom: "Code de l'organisation judiciaire", abr: ["coj", c("organisation\\s+judiciaire|org[\\s.]*jud")] },
    { id: "crpa", nom: "Code des relations entre le public et l'administration", abr: ["crpa", c("relations\\s+entre\\s+le\\s+public\\s+et\\s+l'\\s*administration")] },
    { id: "cgct", nom: "Code général des collectivités territoriales", abr: ["cgct", c("general\\s+des\\s+collectivites\\s+territoriales")] },
    { id: "cgppp", nom: "Code général de la propriété des personnes publiques", abr: ["cg3p", "cgppp", c("general\\s+de\\s+la\\s+propriete\\s+des\\s+personnes\\s+publiques")] },
    { id: "cgfp", nom: "Code général de la fonction publique", abr: ["cgfp", c("general\\s+de\\s+la\\s+fonction\\s+publique")] },
    { id: "casf", nom: "Code de l'action sociale et des familles", abr: ["casf", c("action\\s+sociale\\s+et\\s+des\\s+familles")] },
    { id: "ceseda", nom: "Code de l'entrée et du séjour des étrangers et du droit d'asile", abr: ["ceseda"] },
    { id: "csi", nom: "Code de la sécurité intérieure", abr: ["csi", c("securite\\s+interieure|sec[\\s.]*int")] },
    { id: "cjpm", nom: "Code de la justice pénale des mineurs", abr: ["cjpm", c("justice\\s+penale\\s+des\\s+mineurs")] },
    { id: "rur", nom: "Code rural et de la pêche maritime", abr: ["crpm", c("rural(?:\\s+et\\s+de\\s+la\\s+peche\\s+maritime)?|rur")] },
    { id: "educ", nom: "Code de l'éducation", abr: [c("education|educ")] },
    { id: "patr", nom: "Code du patrimoine", abr: [c("patrimoine|patr")] },
    { id: "transp", nom: "Code des transports", abr: [c("transports?|transp")] },
    { id: "energ", nom: "Code de l'énergie", abr: [c("energie|energ")] },
    { id: "sport", nom: "Code du sport", abr: [c("sport")] },
    { id: "elec", nom: "Code électoral", abr: [c("electoral|elect?")] },
  ];

  // Textes qui ne sont pas des codes : on les reconnaît pour ne pas les attribuer au Code civil.
  const HORS_CODE = "cedh|conv[\\s.]*edh|csdhlf|convention|tfue|tue|traite|constitution|const|ddhc|declaration|charte|loi|l[\\s.]+n|decret|ordonnance|directive|reglement|statuts|contrat|avenant|accord|rgpd";

  const MOIS = ["janv(?:ier)?", "fevr?(?:ier)?", "mars", "avr(?:il)?", "mai", "juin", "juill?(?:et)?", "aout", "sept(?:embre)?", "oct(?:obre)?", "nov(?:embre)?", "dec(?:embre)?"];
  const DATE = "(?:\\d{1,2}(?:er)?\\s+(?:" + MOIS.join("|") + ")\\.?\\s+\\d{4}|\\d{1,2}[/.]\\d{1,2}[/.]\\d{4})";

  const FIN = "(?![a-z0-9])\\.?";
  // Après « civ. » ou « com. », une chambre ou une date annoncent un arrêt, pas un code.
  const PAS_ARRET = "(?![\\s.,]*(?:[123]\\s*(?:re|ere|e|eme|°)(?![a-z])|" + DATE + "))";
  const CODE = "(?:" + CODES.map((k) => "(" + k.abr.join("|") + ")").join("|") + ")" + FIN + PAS_ARRET;

  const SUFFIXE = "(?:[\\s-]+(?:bis|ter|quater|quinquies|sexies|septies|octies|nonies|decies)(?![a-z]))?";
  // « 39 A », « 150-0 B ter » : lettres propres aux textes fiscaux.
  const LETTRE_FISCALE = "(?:\\s+[a-z]{1,2}(?=(?:\\s+(?:bis|ter|quater|quinquies))?\\s*,?\\s*(?:du\\s+)?(?:cgi|lpf|code\\s+general\\s+des\\s+impots)(?![a-z])))?";
  const NUM = "(?:(?:lo|[lrda])[\\s.]*\\*?\\s*)?\\d{1,4}(?:er(?![a-z]))?(?:\\s?-\\s?\\d{1,4}){0,3}(?!\\d)" + LETTRE_FISCALE + SUFFIXE;
  const PRECISION = "(?:\\s*,?\\s*(?:(?:al(?:inea)?s?[\\s.]*\\d{1,2}(?:er|e|eme)?|\\d{1,2}(?:er|e|eme)?\\s+al(?:inea)?\\.?|§\\s*\\d+|\\d{1,2}°)(?![a-z0-9])|(?:et\\s+)?s(?:uiv(?:ants?)?)?(?![a-z0-9])\\.?|(?:ancien|anc|nouveau|nouv)(?![a-z])\\.?))*";
  const LISTE = NUM + PRECISION + "(?:\\s*(?:,\\s*et|,\\s*ou|,|;|et|ou|a|à|/)\\s*" + NUM + "(?![a-z°])" + PRECISION + ")*";
  const ART = "(?:articles?|arts?)(?![a-z])\\.?\\s*";
  const LIEN = "\\s*,?\\s*(?:du\\s+|de\\s+la\\s+|de\\s+l'\\s*|des\\s+|dudit\\s+)?(?:(?:nouveau|ancien|anc\\.?)\\s+)?";

  // Avant un code, on tolère aussi « 1240 (Code civil) », « 1240 » : Code civil » ou une virgule lue comme un point.
  const LIEN_CODE = "\\s*[»”\")]*(?:\\s*[,:(-]|\\.(?=\\s*code\\s))?" + LIEN + "(?:(?:precites?|nouveaux|anciens)\\s+(?:du\\s+|de\\s+la\\s+|des\\s+)?)?";

  const RE_ART = new RegExp(ART + "(" + LISTE + ")", "g");
  const RE_NU = new RegExp("(" + NUM + PRECISION + ")\\s*,?\\s*(?:du\\s+)?" + CODE, "g");
  const RE_INV = new RegExp(CODE + "[\\s,:(]*(?:" + ART + "(" + LISTE + ")|((?:lo|[lrd])[\\s.]*\\*?\\s*\\d{1,4}(?:-\\d{1,4}){0,3}(?!\\d)))", "g");
  const RE_CODE_ICI = new RegExp("^" + LIEN_CODE + CODE);
  const RE_HORS_ICI = new RegExp("^" + LIEN + "(" + HORS_CODE + ")(?![a-z])");

  const POURVOI = "\\d{2}\\s?-\\s?\\d{2}[.\\s]?\\d{3}(?!\\d)";
  const RANG = "(?:premiere|deuxieme|troisieme|[123]\\s*(?:re|ere|e|eme|°))";
  const CH = "(?:ch(?:ambre)?[\\s.]*)";
  // En toutes lettres, « chambre » est exigé : « la société commerciale du 3 mai » n'est pas un arrêt.
  const ENTIERE = "(?:assemblee\\s+pleniere|chambre\\s+mixte|" + RANG + "\\s*chambre\\s+civile|chambre\\s+(?:civile(?:\\s+[123](?!\\d))?|commerciale(?:[\\s,]*financiere\\s+et\\s+economique)?|sociale|criminelle|des\\s+requetes))(?![a-z])";
  const ABREGEE =
    "(?:ass[\\s.]*plen(?:iere)?|ch(?:ambre)?[\\s.]*mixte|" + RANG + "\\s*" + CH + "?civ(?:ile)?|" +
    CH + "?(?:civ[\\s.,]*[123](?!\\d)(?:\\s*(?:re|ere|e|eme|°))?|civ|com|soc|crim|req))(?![a-z])\\.?";
  const FORMATION = "(?:" + ENTIERE + "|" + ABREGEE + ")";
  const COUR = "(?:cass|c[\\s.]*cass|cour\\s+de\\s+cassation)(?![a-z])[\\s.,]*";
  // « FS-P+B », « F-D », « P+B+R+I » : mentions de diffusion entre la date et le numéro.
  const DIFFUSION = "(?:[\\s.,;(]*(?:f[sp]?|p|b|d|i|r)(?:\\s*[-+]\\s*[a-z])*(?![a-z])\\)?)?";
  const RE_ARRET = new RegExp("(?:" + COUR + "(" + FORMATION + ")?[\\s.,;(]*(?:du\\s+)?|(" + ENTIERE + "[\\s.,;(]*(?:du\\s+)?|" + ABREGEE + "[\\s.,;(]*))(" + DATE + ")(?:" + DIFFUSION + "[\\s.,;(]*(?:pourvoi\\s*)?(?:n[°o.]?s?\\s*)?(" + POURVOI + "))?", "g");
  const RE_POURVOI = new RegExp("(?:pourvoi\\s*)?n[°o]s?\\s*(" + POURVOI + ")", "g");

  // Minuscules sans accents, longueur inchangée : les positions restent celles du texte d'origine.
  function plier(t) {
    let r = "";
    for (let i = 0; i < t.length; i++) {
      const ch = t[i];
      if ("’‘ʼ`´".includes(ch)) r += "'";
      else if ("‐‑‒–—−".includes(ch)) r += "-";
      else if (ch === "º") r += "°";
      else if (ch === "à") r += ch; // « 1231 à 1231-7 » ne doit pas donner « A. 1231-7 »
      else if (/\s/.test(ch)) r += " ";
      else {
        const b = ch.normalize("NFD")[0].toLowerCase();
        r += b.length === 1 ? b : ch;
      }
    }
    return r;
  }

  const lettreOuChiffre = (ch) => !!ch && /[a-z0-9]/.test(ch);
  function codeDuMatch(m, depart) {
    for (let i = 0; i < CODES.length; i++) if (m[depart + i] !== undefined) return CODES[i];
    return null;
  }
  function normaliserNumero(s) {
    const m = /^(lo|[lrda])?[\s.]*(\*)?\s*(.*)$/.exec(s.trim());
    let n = m[3].replace(/\s*-\s*(?=\d)/g, "-").replace(/^(\d+)er$/, "$1").replace(/\s+/g, " ");
    n = n.replace(/ ([a-z]{1,2})(?= |$)/g, (x) => x.toUpperCase());
    return (m[1] ? m[1].toUpperCase() : "") + (m[2] || "") + n;
  }

  function detecter(texte, options) {
    const opt = options || {};
    const t = plier(texte);
    const libre = new Array(t.length).fill(true);
    const refs = [];
    const estLibre = (a, b) => { for (let i = a; i < b; i++) if (!libre[i]) return false; return true; };
    const occuper = (a, b) => { for (let i = a; i < b; i++) libre[i] = false; };

    // ancre : fin de la mention entière (« article 637 code civil »), où poser la loupe.
    function ajouterArticles(debutListe, liste, code, base, finMention) {
      const premier = refs.length;
      const re = new RegExp("(" + NUM + ")(" + PRECISION + ")", "g");
      const finListe = debutListe + liste.length;
      let m;
      re.lastIndex = debutListe;
      while ((m = re.exec(t)) && m.index < finListe) {
        // « 1231 a 1231-7 » sans accent : le « a » minuscule est un mot, pas le préfixe « A. ».
        if (/^a\s/.test(m[1]) && texte[m.index] === "a") { re.lastIndex = m.index + 1; continue; }
        const al = /al(?:inea)?s?[\s.]*(\d{1,2})|(\d{1,2})(?:er|e|eme)?\s+al/.exec(m[2]);
        const debut = m.index;
        const r = Object.assign({ type: "article", debut, fin: debut + m[0].length, numero: normaliserNumero(m[1]) }, base);
        if (code) { r.code = code.id; r.nomCode = code.nom; }
        if (al) r.alinea = Number(al[1] || al[2]);
        if (/anc/.test(m[2])) r.ancien = true;
        if (/(^|[^a-z])s(uiv|[^a-z]|$)/.test(m[2])) r.etSuivants = true;
        r.extrait = texte.slice(r.debut, r.fin);
        r.ancre = r.fin;
        refs.push(r);
      }
      if (refs.length > premier && finMention) refs[refs.length - 1].ancre = Math.max(finMention, refs[refs.length - 1].fin);
    }
    function parcourir(re, f) {
      re.lastIndex = 0;
      let m;
      while ((m = re.exec(t))) {
        if (lettreOuChiffre(t[m.index - 1]) || !estLibre(m.index, m.index + m[0].length) || f(m) === false) re.lastIndex = m.index + 1;
      }
    }

    // 1. Arrêts d'abord, pour que « Civ. 1re » ne soit jamais pris pour le Code civil.
    parcourir(RE_ARRET, (m) => {
      const fin = m.index + m[0].length;
      const r = { type: "arret", debut: m.index, fin, extrait: texte.slice(m.index, fin), formation: nomFormation(m[1] || m[2]), date: texte.substr(m.index + m[0].indexOf(m[3]), m[3].length).replace(/\s+/g, " ") };
      if (m[4]) r.pourvoi = normaliserPourvoi(m[4]);
      refs.push(r); occuper(m.index, fin);
    });
    parcourir(RE_POURVOI, (m) => {
      const fin = m.index + m[0].length;
      refs.push({ type: "arret", debut: m.index, fin, extrait: texte.slice(m.index, fin), pourvoi: normaliserPourvoi(m[1]) });
      occuper(m.index, fin);
    });

    // 2. « art. 1240 et 1241 C. civ. », avec ou sans code derrière.
    const sansCode = [];
    parcourir(RE_ART, (m) => {
      const debutListe = m.index + m[0].length - m[1].length;
      const fin = m.index + m[0].length;
      const suite = t.slice(fin, fin + 120);
      const base = {};
      if (/anc(?:iens?)?\.?\s*$/.test(t.slice(Math.max(0, m.index - 10), m.index))) base.ancien = true;
      const h = RE_HORS_ICI.exec(suite);
      const k = RE_CODE_ICI.exec(suite);
      if (k && estLibre(fin, fin + k[0].length)) {
        if (/(^|[^a-z])anc(ien)?(?![a-z])/.test(k[0].slice(0, 25))) base.ancien = true;
        ajouterArticles(debutListe, m[1], codeDuMatch(k, 1), base, fin + k[0].length);
        occuper(m.index, fin + k[0].length);
      } else if (h) {
        occuper(m.index, fin + h[0].length);
      } else {
        sansCode.push([m.index, fin, debutListe, m[1], base]);
        return false;
      }
    });

    // 3. « C. civ., art. 1240 ».
    parcourir(RE_INV, (m) => {
      const n = CODES.length;
      const liste = m[n + 1] || m[n + 2];
      ajouterArticles(m.index + m[0].length - liste.length, liste, codeDuMatch(m, 1), {});
      occuper(m.index, m.index + m[0].length);
    });

    // 4. « 645 cciv », « L. 225-38 com. », sans le mot « article ».
    parcourir(RE_NU, (m) => {
      const code = codeDuMatch(m, 2);
      const avant = t.slice(Math.max(0, m.index - 14), m.index);
      const pur = /^\d{1,4}(?![\d-])/.test(m[1]);
      if (/(?:n°|[-/.,]|\d)\s*$/.test(avant) && !/[a-z]\.\s*$|[,]\s*$/.test(avant)) return false;
      if (new RegExp("(?:" + MOIS.join("|") + ")\\.?\\s*$").test(avant)) return false;
      // « 25 CP » (congés payés), « 3 com » : un nombre seul ne suffit pas pour ces codes.
      if (pur && !code.nu) return false;
      ajouterArticles(m.index, m[1], code, {}, m.index + m[0].length);
      occuper(m.index, m.index + m[0].length);
    });

    // 5. Articles sans code : code par défaut, signalé comme supposé.
    const defaut = CODES.find((k) => k.id === opt.codeParDefaut) || null;
    for (const [a, b, d, liste, base] of sansCode) {
      if (!estLibre(a, b)) continue;
      ajouterArticles(d, liste, defaut, Object.assign({ codeSuppose: true }, base));
      occuper(a, b);
    }
    for (const r of refs) if (!r.ancre) r.ancre = r.fin;
    return refs.sort((x, y) => x.debut - y.debut);
  }

  function normaliserPourvoi(s) {
    const d = s.replace(/\D/g, "");
    return d.slice(0, 2) + "-" + d.slice(2, 4) + "." + d.slice(4);
  }
  function nomFormation(s) {
    if (!s) return undefined;
    const n = /[123]/.exec(s.replace("premiere", "1").replace("deuxieme", "2").replace("troisieme", "3"));
    if (/plen/.test(s)) return "Assemblée plénière";
    if (/mixte/.test(s)) return "Chambre mixte";
    if (/civ/.test(s)) return n ? ["1re", "2e", "3e"][n[0] - 1] + " chambre civile" : "Chambre civile";
    if (/com/.test(s)) return "Chambre commerciale";
    if (/soc/.test(s)) return "Chambre sociale";
    if (/crim/.test(s)) return "Chambre criminelle";
    return "Chambre des requêtes";
  }

  const api = { detecter, CODES: CODES.map(({ id, nom }) => ({ id, nom })) };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else root.DetecteurJuridique = api;
})(typeof globalThis !== "undefined" ? globalThis : this);
