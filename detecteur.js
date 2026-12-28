// Détecteur de références juridiques françaises (articles de code et arrêts de la Cour de cassation).
// Sans dépendance : utilisable dans une page web, dans Node, ou dans une app Mac via JavaScriptCore.
// detecter(texte, { codeParDefaut: "civ" }) -> [{ type, debut, fin, extrait, ... }]
(function (root) {
  "use strict";

  // Tout est construit ici, pour pouvoir y mêler les abréviations de l'utilisateur ; voir « configurer », à la fin.
  function creer(PERSO) {
  // Pour ajouter une abréviation : compléter « abr » (sans accents, en minuscules).
  // « c(...) » accepte « code de la X », « C. X », « c X » et « cX ».
  // nu : le code numérote ses articles sans lettre (637), donc « 637 cciv » suffit sans « art. ».
  const c = (x) => "(?:code\\s*(?:de\\s+la\\s+|de\\s+l'\\s*|du\\s+|des\\s+|de\\s+)?|c[\\s.]+(?:de\\s+la\\s+|de\\s+l'\\s*|du\\s+|des\\s+|de\\s+)|c[\\s.]*)(?:" + x + ")";
  // Sigle, collé ou avec des points : « CGI », « C.G.I. », « C. G. I. ».
  const s = (x) => x + "|" + x.split("").join("\\.\\s?") + "(?!\\.[a-z](?![a-z]))";
  const BASE = [
    // Du plus long au plus court : « C. pr. civ. exéc. » avant « C. pr. civ. », « CP et CE » avant « CP ».
    { id: "cpce", nom: "Code des procédures civiles d'exécution", abr: [s("cpce"), "cpc[\\s.]*exec(?:ution)?", c("procedures\\s+civiles\\s+d'execution|pr[\\s.]*(?:civ[\\s.]*)?exec|proc[\\s.]*civ[\\s.]*exec")] },
    { id: "postes", nom: "Code des postes et des communications électroniques", abr: ["cp(?:\\s?et\\s?|\\s?&\\s?)ce", c("postes(?:\\s+et\\s+(?:des\\s+)?communications\\s+electroniques|[\\s.]*(?:et\\s+)?comm?[\\s.]*elec(?:tr)?)?|p[\\s.]*(?:et\\s+)?com(?:m|mun)?[\\s.]*electr?")] },
    { id: "cpc", nom: "Code de procédure civile", nu: true, abr: ["n?cpc", s("cpc"), "n\\.\\s?c\\.\\s?p\\.\\s?c", c("proc(?:edure)?[\\s.]*civ(?:ile)?|pr[\\s.]*civ")] },
    { id: "cpp", nom: "Code de procédure pénale", nu: true, abr: [s("cpp"), c("proc(?:edure)?[\\s.]*pen(?:ale)?|pr[\\s.]*pen")] },
    { id: "civ", nom: "Code civil", nu: true, abr: [c("civil|civ"), s("cc"), "civil", "civ"] },
    { id: "ccp", nom: "Code de la commande publique", abr: [s("ccp"), c("commande\\s+publique|com[\\s.]*publ?|cde[\\s.]*publ?")] },
    { id: "com", nom: "Code de commerce", abr: [c("commerce|com"), "com"] },
    { id: "cp", nom: "Code pénal", abr: [c("penal|pen"), s("cp"), "ncp", "pen"] },
    { id: "travmar", nom: "Code du travail maritime", abr: [c("travail\\s+maritime|trav[\\s.]*mar(?:it)?")] },
    { id: "trav", nom: "Code du travail", abr: [c("travail|trav"), s("ct"), "cdt", "trav"] },
    { id: "cpi", nom: "Code de la propriété intellectuelle", abr: [s("cpi"), c("propriete\\s+intellectuelle|propr?[\\s.]*int(?:ell?)?")] },
    { id: "conso", nom: "Code de la consommation", abr: [c("consommation|consom|conso"), "consom", "conso"] },
    // « Cass. » désigne la Cour de cassation : « C. ass. » n'est reconnu qu'avec un point ou une espace.
    { id: "assur", nom: "Code des assurances", abr: [c("assurances?|assur"), "c[\\s.]+ass", "assur"] },
    { id: "mut", nom: "Code de la mutualité", abr: [c("mutualite|mut")] },
    { id: "css", nom: "Code de la sécurité sociale", abr: [s("css"), c("securite\\s+sociale|sec[\\s.]*soc")] },
    { id: "cmf", nom: "Code monétaire et financier", abr: [s("cmf"), "co[\\s.]*mo[\\s.]*fi", c("monetaire\\s+et\\s+financier|mon(?:et)?[\\s.]*(?:et\\s+)?fin")] },
    { id: "cgi", nom: "Code général des impôts", nu: true, abr: [s("cgi"), c("general\\s+des\\s+impots|gen[\\s.]*(?:des\\s+)?imp(?:ots)?")] },
    { id: "lpf", nom: "Livre des procédures fiscales", abr: [s("lpf"), "livre\\s+des\\s+procedures\\s+fiscales|l(?:iv(?:re)?)?[\\s.]*(?:des\\s+)?pr(?:oc(?:ed(?:ures)?)?)?[\\s.]*fisc(?:ales)?"] },
    { id: "cibs", nom: "Code des impositions sur les biens et services", abr: [s("cibs"), c("impositions?\\s+sur\\s+les\\s+biens\\s+et\\s+(?:les\\s+)?services|imp[\\s.]*(?:sur\\s+les\\s+)?b(?:iens)?[\\s.]*(?:et\\s+)?serv(?:ices)?")] },
    { id: "csp", nom: "Code de la santé publique", abr: [s("csp"), c("sante\\s+publique|sante\\s+publ?|sant[\\s.]*publ?")] },
    { id: "cch", nom: "Code de la construction et de l'habitation", abr: [s("cch"), c("construction\\s+et\\s+de\\s+l'\\s*habitation|constr(?:uction)?(?:[\\s.]*(?:et\\s+)?(?:de\\s+l'\\s*)?hab(?:it(?:ation)?)?)?")] },
    { id: "urb", nom: "Code de l'urbanisme", abr: [c("urbanisme|urba?")] },
    { id: "env", nom: "Code de l'environnement", abr: [c("environnement|environ|envir|env")] },
    { id: "route", nom: "Code de la route", abr: [c("route|rte")] },
    { id: "cja", nom: "Code de justice administrative", abr: [s("cja"), c("justice\\s+administrative|just[\\s.]*adm")] },
    { id: "coj", nom: "Code de l'organisation judiciaire", abr: [s("coj"), c("organisation\\s+judiciaire|org[\\s.]*jud")] },
    { id: "crpa", nom: "Code des relations entre le public et l'administration", abr: [s("crpa"), c("relations\\s+entre\\s+le\\s+public\\s+et\\s+l'\\s*administration|rel(?:ations)?[\\s.]*(?:entre\\s+le\\s+)?publ?(?:ic)?[\\s.]*(?:et\\s+)?(?:l'\\s*)?adm(?:in(?:istration)?)?")] },
    { id: "cgct", nom: "Code général des collectivités territoriales", abr: [s("cgct"), c("general\\s+des\\s+collectivites\\s+territoriales|gen[\\s.]*(?:des\\s+)?coll(?:ect(?:iv)?)?[\\s.]*terr(?:it)?")] },
    { id: "cgppp", nom: "Code général de la propriété des personnes publiques", abr: ["cg3p", s("cgppp"), c("general\\s+de\\s+la\\s+propriete\\s+des\\s+personnes\\s+publiques|gen[\\s.]*(?:de\\s+la\\s+)?propr[\\s.]*(?:des\\s+)?pers[\\s.]*publ?")] },
    { id: "cgfp", nom: "Code général de la fonction publique", abr: [s("cgfp"), c("general\\s+de\\s+la\\s+fonction\\s+publique|gen[\\s.]*(?:de\\s+la\\s+)?fonct?[\\s.]*publ?")] },
    { id: "casf", nom: "Code de l'action sociale et des familles", abr: [s("casf"), c("action\\s+sociale\\s+et\\s+des\\s+familles|act(?:ion)?[\\s.]*soc(?:iale)?(?:[\\s.]*(?:et\\s+)?(?:des\\s+)?fam(?:illes)?)?")] },
    { id: "ceseda", nom: "Code de l'entrée et du séjour des étrangers et du droit d'asile", abr: [s("ceseda"), c("entree\\s+et\\s+du\\s+sejour\\s+des\\s+etrangers(?:\\s+et\\s+du\\s+droit\\s+d'\\s*asile)?|etrangers|etr")] },
    { id: "csi", nom: "Code de la sécurité intérieure", abr: [s("csi"), c("securite\\s+interieure|sec[\\s.]*int")] },
    { id: "cjpm", nom: "Code de la justice pénale des mineurs", abr: [s("cjpm"), c("justice\\s+penale\\s+des\\s+mineurs|just[\\s.]*pen[\\s.]*(?:des\\s+)?min(?:eurs)?")] },
    { id: "rur", nom: "Code rural et de la pêche maritime", abr: [s("crpm"), c("rural(?:\\s+et\\s+de\\s+la\\s+peche\\s+maritime)?|rur(?:[\\s.]*(?:et\\s+)?(?:de\\s+la\\s+)?peche[\\s.]*mar(?:it)?)?")] },
    { id: "educ", nom: "Code de l'éducation", abr: [c("education|educ")] },
    { id: "patr", nom: "Code du patrimoine", abr: [c("patrimoine|patr(?:im)?")] },
    { id: "transp", nom: "Code des transports", abr: [c("transports?|transp")] },
    { id: "energ", nom: "Code de l'énergie", abr: [c("energie|energ")] },
    { id: "sport", nom: "Code du sport", abr: [c("sports?")] },
    { id: "elec", nom: "Code électoral", abr: [c("electoral|elect?")] },
    { id: "defense", nom: "Code de la défense", abr: [c("defense|def")] },
    { id: "douanes", nom: "Code des douanes", nu: true, abr: [c("douanes?|douan")] },
    { id: "expro", nom: "Code de l'expropriation pour cause d'utilité publique", abr: [c("expropriation(?:\\s+pour\\s+cause\\s+d'\\s*utilite\\s+publique)?|expro?")] },
    { id: "forest", nom: "Code forestier (nouveau)", abr: [c("forestier(?:\\s*\\(?nouveau\\)?)?|forest|for")] },
    { id: "cjf", nom: "Code des juridictions financières", abr: [s("cjf"), c("juridictions\\s+financieres|jur(?:id)?[\\s.]*fin(?:anc)?")] },
    { id: "cjm", nom: "Code de justice militaire", abr: [s("cjm"), c("justice\\s+militaire(?:\\s*\\(?nouveau\\)?)?|just[\\s.]*mil(?:it)?")] },
    { id: "minier", nom: "Code minier (nouveau)", abr: [c("minier(?:\\s*\\(?nouveau\\)?)?|min")] },
    { id: "penit", nom: "Code pénitentiaire", abr: [c("penitentiaire|penit")] },
    { id: "cpcmr", nom: "Code des pensions civiles et militaires de retraite", abr: [s("cpcmr"), c("pensions\\s+civiles\\s+et\\s+militaires(?:\\s+de\\s+retraite)?|pens[\\s.]*civ[\\s.]*(?:et\\s+)?mil(?:it)?(?:[\\s.]*retr?)?|pens[\\s.]*retr(?:aite)?(?![\\s.]*marins)")] },
    { id: "cpmivg", nom: "Code des pensions militaires d'invalidité et des victimes de guerre", abr: ["cpmivg", c("pensions\\s+militaires\\s+d'\\s*invalidite(?:\\s+et\\s+des\\s+victimes\\s+de\\s+(?:la\\s+)?guerre)?|pens[\\s.]*mil(?:it)?(?:[\\s.]*inv(?:al(?:id)?)?)?")] },
    { id: "rech", nom: "Code de la recherche", abr: [c("recherche|rech")] },
    { id: "servnat", nom: "Code du service national", abr: [c("service\\s+national|serv[\\s.]*nat")] },
    { id: "tour", nom: "Code du tourisme", abr: [c("tourisme|tour")] },
    { id: "voirie", nom: "Code de la voirie routière", abr: [s("cvr"), c("voirie(?:[\\s.]*rout(?:iere)?)?")] },
    { id: "artis", nom: "Code de l'artisanat", abr: [c("artisanat|artis")] },
    { id: "avia", nom: "Code de l'aviation civile", abr: [c("aviation(?:\\s+civile)?|av(?:iat)?[\\s.]*civ")] },
    { id: "cine", nom: "Code du cinéma et de l'image animée", abr: [s("ccia"), c("cinema(?:\\s+et\\s+de\\s+l'\\s*image\\s+animee)?|cin(?:em)?")] },
    { id: "legion", nom: "Code de la Légion d'honneur, de la Médaille militaire et de l'ordre national du Mérite", abr: [c("legion\\s+d'\\s*honneur(?:\\s*,?\\s*(?:et\\s+)?de\\s+la\\s+medaille\\s+militaire(?:\\s+et\\s+de\\s+l'\\s*ordre\\s+national\\s+du\\s+merite)?)?|leg[\\s.]*(?:d'\\s*)?hon(?:n(?:eur)?)?")] },
    { id: "ports", nom: "Code des ports maritimes", abr: [c("ports[\\s.]*mar(?:it(?:imes)?)?")] },
    { id: "dometat", nom: "Code du domaine de l'Etat", abr: [c("domaine\\s+de\\s+l'\\s*etat|dom[\\s.]*(?:de\\s+l'\\s*)?etat")] },
    { id: "domfluv", nom: "Code du domaine public fluvial et de la navigation intérieure", abr: [c("domaine\\s+public\\s+fluvial(?:\\s+et\\s+de\\s+la\\s+navigation\\s+interieure)?|dom[\\s.]*publ?[\\s.]*fluv(?:ial)?")] },
    { id: "marins", nom: "Code des pensions de retraite des marins français du commerce, de pêche ou de plaisance", abr: [c("pensions\\s+de\\s+retraite\\s+des\\s+marins(?:\\s+francais\\s+du\\s+commerce,?\\s+de\\s+peche\\s+ou\\s+de\\s+plaisance)?|pens[\\s.]*retr[\\s.]*marins")] },
    { id: "instmon", nom: "Code des instruments monétaires et des médailles", abr: [c("instruments\\s+monetaires(?:\\s+et\\s+des\\s+medailles)?|inst(?:r)?[\\s.]*mon(?:et)?")] },
    { id: "archi", nom: "Code de déontologie des architectes", abr: [c("deontologie\\s+des\\s+architectes|deont[\\s.]*arch(?:it)?")] },
    { id: "cfas", nom: "Code de la famille et de l'aide sociale", abr: [s("cfas"), c("famille\\s+et\\s+de\\s+l'\\s*aide\\s+sociale|fam[\\s.]*(?:et\\s+)?aide\\s+soc(?:iale)?")] },
    { id: "cdpmm", nom: "Code disciplinaire et pénal de la marine marchande", abr: [s("cdpmm"), c("disciplinaire\\s+et\\s+penal\\s+de\\s+la\\s+marine\\s+marchande|disc[\\s.]*(?:et\\s+)?pen[\\s.]*mar[\\s.]*march")] },
    { id: "commnc", nom: "Code des communes de la Nouvelle-Calédonie", abr: [c("communes\\s+(?:de\\s+la\\s+)?nouvelle[\\s-]*caledonie|communes\\s+nc")] },
    { id: "communes", nom: "Code des communes", abr: [c("communes(?!\\s+(?:de\\s+la\\s+)?nouvelle)")] },
  ];
  // Celles de l'utilisateur passent avant.
  const CODES = [...PERSO.codes.map((p) => Object.assign({}, BASE.find((k) => k.id === p.id), { abr: [p.motif] })), ...BASE];

  // Textes qui ne sont pas des codes : on les reconnaît pour ne pas les attribuer au Code civil.
  const HORS_CODE = "protocole|cedh|conv[\\s.]*edh|csdhlf|convention|tfue|tue|traite|constitution|const|ddhc|declaration|charte|loi|l[\\s.]+n|decret|ordonnance|directive|reglement|statuts|contrat|avenant|accord|rgpd|arretes?|circulaire|deliberation|annexe|cide|pidcp|pidesc|dudh|cvim|ccag|cgv|ccn|rin|ani";

  const MOIS = ["janv(?:ier)?", "fevr?(?:ier)?", "mars", "avr(?:il)?", "mai", "juin", "juill?(?:et)?", "aout", "sept(?:embre)?", "oct(?:obre)?", "nov(?:embre)?", "dec(?:embre)?"];
  const DATE = "(?:\\d{1,2}(?:er)?\\s+(?:" + MOIS.join("|") + ")\\.?\\s+\\d{4}|\\d{1,2}[/.]\\d{1,2}[/.]\\d{4})";

  const FIN = "(?![a-z0-9])\\.?";
  // Après « civ. » ou « com. », une chambre ou une date annoncent un arrêt, pas un code.
  // Mais « du code du travail. 2° ALORS QUE » : « 2° » annonce un paragraphe.
  const PAS_ARRET = "(?![\\s.,]*(?:[123]\\s*(?:re|ere|e|eme)(?![a-z])|" + DATE + "))";
  // « C. com. loc. » (Alsace-Moselle), « C. trav. Mayotte », « C. trav. mar. », « CGI, ann. III » : ce sont d'autres textes.
  const PAS_VOISIN = "(?!\\.?\\s*,?\\s*(?:loc(?:al)?|(?:applicable\\s+)?(?:de\\s+|a\\s+)?mayotte|mar(?:it(?:ime)?)?|ann(?:exe)?)(?![a-z]))";
  const CODE = "(?:" + CODES.map((k) => "(" + k.abr.join("|") + ")").join("|") + ")" + FIN + PAS_VOISIN + PAS_ARRET;

  const SUFFIXE = "(?:[\\s-]+(?:bis|ter|quater|quinquies|sexies|septies|octies|nonies|(?:un|duo|ter|quater|quin|sex|sept|octo|novo)?decies|vicies)(?![a-z]))?";
  // « 39 A », « 150-0 B ter » : lettres propres aux textes fiscaux. Mais pas le « du » de « 256 du code général des impôts ».
  const LETTRE_FISCALE = "(?:\\s+(?!(?:du|de|et|ou|au)(?![a-z]))[a-z]{1,2}(?=(?:\\s+(?:bis|ter|quater|quinquies|sexies|septies|octies|nonies|decies))?\\s*,?\\s*(?:du\\s+)?(?:cgi|c\\.\\s?g\\.\\s?i|lpf|css|livre\\s+des\\s+procedures\\s+fiscales|code\\s+(?:general\\s+des\\s+impots|de\\s+la\\s+securite\\s+sociale|des\\s+douanes))(?![a-z])))?";
  const NUM = "(?:(?:lo|[lrda])[\\s.]*\\*?\\s*)?\\d{1,4}(?:er(?![a-z]))?(?:\\s?-\\s?\\d{1,4}){0,3}(?!\\d|\\s+(?:" + MOIS.join("|") + ")(?![a-z]))" + LETTRE_FISCALE + SUFFIXE + LETTRE_FISCALE + SUFFIXE;
  const PRECISION = "(?:\\s*,?\\s*(?:(?:al(?:inea)?s?[\\s.]*\\d{1,2}(?:er|e|eme)?|\\d{1,2}(?:er|e|eme)?\\s+al(?:inea)?\\.?|§\\s*\\d+|\\d{1,2}°)(?![a-z0-9])|(?:et\\s+)?s(?:uiv(?:ants?)?)?(?![a-z0-9])\\.?|(?:ancien|anc|nouveau|nouv)(?![a-z])\\.?))*";
  // « ¤ » : l'écran a été lu en deux morceaux, « 1240 à » puis « 1244 ». Et « a' » est un « à » mal lu.
  const LISTE = NUM + PRECISION + "(?:\\s*(?:,\\s*et|,\\s*ou|,|;|et|ou|(?:¤\\s*)?[aà](?![a-z])'?(?:\\s*¤)?|a|à|/)\\s*" + NUM + "(?![a-z°])" + PRECISION + ")*";
  const A_LETTRES = new Set(["cgi", "lpf", "css", "douanes"]);
  const ART = "(?:articles?|arts?)(?![a-z])\\.?\\s*";
  const LIEN = "\\s*,?\\s*(?:du\\s+|de\\s+la\\s+|de\\s+l'\\s*|des\\s+|dudit\\s+)?(?:(?:nouveau|ancien|anc\\.?)\\s+)?";

  // Avant un code, on tolère aussi « 1240 (Code civil) », « 1240 » : Code civil » ou une virgule lue comme un point.
  const LIEN_CODE = "\\s*[»”\")]*(?:\\s*[,:(-]|\\.(?=\\s*code\\s))?" + LIEN + "(?:(?:precites?|nouveaux|anciens)\\s+(?:du\\s+|de\\s+la\\s+|des\\s+)?)?";

  const RE_ART = new RegExp(ART + "(" + LISTE + ")", "g");
  // « \b » : ne commencer qu'au début d'un mot évite presque toute la recherche.
  const RE_NU = new RegExp("\\b((?:" + NUM + "\\s*à\\s*)?" + NUM + PRECISION + ")\\s*,?\\s*(?:du\\s+)?" + CODE, "g");
  const RE_INV = new RegExp("\\b" + CODE + "[\\s,:(]*(?:" + ART + "(" + LISTE + ")|((?:lo|[lrd])[\\s.]*\\*?\\s*\\d{1,4}(?:-\\d{1,4}){0,3}(?!\\d)))", "g");
  const RE_CODE_ICI = new RegExp("^" + LIEN_CODE + CODE);

  const RE_CODE_INCONNU = new RegExp("^" + LIEN_CODE + "code\\s+(?:d|general)[a-z]*[\\s']");

  // Lois, ordonnances et décrets non codifiés : « loi n° 91-647 du 10 juillet 1991 », « L. n° 89-462 », « décr. du 17 mars 1967 ».
  const NUM_TEXTE = "n?\\s*[°ºo]?s?\\s*(\\d{2,4}\\s?-\\s?\\d{1,5})(?!\\d)";
  const NATURE = "(?:(loi)(?:\\s+(?:organique|constitutionnelle))?|(ordonnance|ord(?=[\\s.]+(?:n|du)[\\s°º]))|(decret(?:-loi)?|decr(?=[\\s.]))|(l(?=[\\s.]+n\\s*[°ºo]|[\\s.]+(?:du\\s+)?" + DATE + "))|(d(?=\\.\\s*n\\s*[°ºo])))(?![a-z])\\.?";
  const DU_TEXTE = "\\s*,?\\s*(?:(?:du|en\\s+date\\s+du)\\s+)?";
  // Surnoms sans ambiguïté, et dates qui désignent presque toujours le même texte. Motif, nature, numéro, date.
  // L'application compare la date avec celle de la base et prévient si elles diffèrent.
  const LOIS = [
    ["badinter", "loi", "85-677", "5 juillet 1985"], ["hoguet", "loi", "70-9", "2 janvier 1970"], ["toubon", "loi", "94-665", "4 août 1994"],
    ["(?:malandain[\\s-]*)?mermaz", "loi", "89-462", "6 juillet 1989"], ["informatique\\s+et\\s+libertes", "loi", "78-17", "6 janvier 1978"],
    ["kouchner", "loi", "2002-303", "4 mars 2002"], ["carrez", "loi", "96-1107", "18 décembre 1996"], ["alur", "loi", "2014-366", "24 mars 2014"],
    ["elan", "loi", "2018-1021", "23 novembre 2018"], ["pinel", "loi", "2014-626", "18 juin 2014"], ["sapin\\s+(?:2|ii)", "loi", "2016-1691", "9 décembre 2016"],
    ["macron", "loi", "2015-990", "6 août 2015"], ["pacte", "loi", "2019-486", "22 mai 2019"],
    ["de\\s+1901", "loi", "", "1er juillet 1901"], ["de\\s+1905", "loi", "", "9 décembre 1905"], ["de\\s+1881", "loi", "", "29 juillet 1881"], ["de\\s+1965", "loi", "65-557", "10 juillet 1965"],
    ["", "loi", "91-647", "10 juillet 1991"], ["", "loi", "71-1130", "31 décembre 1971"], ["", "loi", "75-1334", "31 décembre 1975"], ["", "loi", "91-650", "9 juillet 1991"],
    ["", "ordonnance", "2016-131", "10 février 2016"], ["", "decret", "67-223", "17 mars 1967"],
  ];
  // Surnoms seulement : d'autres lois portent parfois la même date, qui ne suffit donc pas à les désigner.
  const SURNOMS = [
    ["lil", "loi", "78-17", "6 janvier 1978"], ["lcen|confiance\\s+dans\\s+l'\\s*economie\\s+numerique", "loi", "2004-575", "21 juin 2004"],
    ["le\\s+pors", "loi", "83-634", "13 juillet 1983"], ["leotard", "loi", "86-1067", "30 septembre 1986"], ["mop", "loi", "85-704", "12 juillet 1985"],
    ["littoral", "loi", "86-2", "3 janvier 1986"], ["montagne", "loi", "85-30", "9 janvier 1985"], ["besson", "loi", "90-449", "31 mai 1990"], ["gayssot", "loi", "90-615", "13 juillet 1990"],
    ["sapin(?:\\s+(?:1|i))?", "loi", "93-122", "29 janvier 1993"], ["madelin", "loi", "94-126", "11 février 1994"], ["barnier", "loi", "95-101", "2 février 1995"], ["galland", "loi", "96-588", "1er juillet 1996"],
    ["guigou", "loi", "2000-516", "15 juin 2000"], ["fauchon", "loi", "2000-647", "10 juillet 2000"], ["sru", "loi", "2000-1208", "13 décembre 2000"], ["nre", "loi", "2001-420", "15 mai 2001"],
    ["perben\\s+(?:2|ii)", "loi", "2004-204", "9 mars 2004"], ["leonetti", "loi", "2005-370", "22 avril 2005"], ["claeys[\\s-]*leonetti", "loi", "2016-87", "2 février 2016"], ["dadvsi", "loi", "2006-961", "1er août 2006"],
    ["dalo", "loi", "2007-290", "5 mars 2007"], ["lru", "loi", "2007-1199", "10 août 2007"], ["lme", "loi", "2008-776", "4 août 2008"], ["molle|boutin", "loi", "2009-323", "25 mars 2009"], ["hadopi", "loi", "2009-669", "12 juin 2009"],
    ["hpst", "loi", "2009-879", "21 juillet 2009"], ["cope[\\s-]*zimmermann", "loi", "2011-103", "27 janvier 2011"], ["jarde", "loi", "2012-300", "5 mars 2012"], ["maptam", "loi", "2014-58", "27 janvier 2014"],
    ["hamon", "loi", "2014-344", "17 mars 2014"], ["florange", "loi", "2014-384", "29 mars 2014"], ["notre", "loi", "2015-991", "7 août 2015"], ["rebsamen", "loi", "2015-994", "17 août 2015"],
    ["el\\s+khomri|travail", "loi", "2016-1088", "8 août 2016"], ["(?:pour\\s+une\\s+)?republique\\s+numerique", "loi", "2016-1321", "7 octobre 2016"], ["j21", "loi", "2016-1547", "18 novembre 2016"],
    ["(?:sur\\s+le\\s+)?devoir\\s+de\\s+vigilance", "loi", "2017-399", "27 mars 2017"], ["schiappa", "loi", "2018-703", "3 août 2018"], ["avenir\\s+professionnel", "loi", "2018-771", "5 septembre 2018"], ["egalim(?:\\s+(?:1|i)(?![a-z]))?(?!\\s*[23i])", "loi", "2018-938", "30 octobre 2018"],
    ["soilihi", "loi", "2019-744", "19 juillet 2019"], ["blanquer", "loi", "2019-791", "26 juillet 2019"], ["agec", "loi", "2020-105", "10 février 2020"], ["avia", "loi", "2020-766", "24 juin 2020"], ["asap", "loi", "2020-1525", "7 décembre 2020"],
    ["climat(?:\\s+et\\s+resilience)?", "loi", "2021-1104", "22 août 2021"], ["rixain", "loi", "2021-1774", "24 décembre 2021"], ["3ds", "loi", "2022-217", "21 février 2022"], ["sren", "loi", "2024-449", "21 mai 2024"],
  ];
  const NOMMEES = LOIS.filter((l) => l[0]).concat(SURNOMS);
  const SURNOM = "(" + NOMMEES.map((l) => l[0]).join("|") + ")(?![a-z0-9])";
  // Sept groupes : cinq natures, numéro, date (ou date seule), puis le surnom après « loi ».
  const TEXTE = "(?:" + NATURE + "\\s*(?:" + NUM_TEXTE + "(?:" + DU_TEXTE + "(" + DATE + "))?|" + DU_TEXTE + "(" + DATE + "))|(?:loi\\s+|l[\\s.]+|(?=(?:lcen|lil)(?![a-z0-9])))(?:dite\\s+)?[«\"“]?\\s*" + SURNOM + "[»\"”]?(?:\\s*,?\\s*(?:(?:n\\s*[°ºo]\\s*[\\d-]+\\s+)?du\\s+)" + DATE + ")?)";
  const CONSTITUTION = "(const(?:it)?(?=\\.|[\\s,;)]|$)\\.?|constitution(?:\\s+(?:du\\s+4\\s+octobre\\s+1958|de\\s+1958|francaise))?(?!\\s+(?:du|de|des|d')(?![a-z])|\\s+[a-z]*(?:elle|aine|ande|ienne|aise|ique)(?![a-z])))(?![a-z])";
  const RE_TEXTE_ICI = new RegExp("^\\s*[»”\")]*(?:\\s*[(-])?" + LIEN + "(?:" + TEXTE + "|" + CONSTITUTION + ")");
  const RE_TEXTE_INV = new RegExp("\\b(?:" + TEXTE + "|" + CONSTITUTION + ")[\\s,:(-]*" + ART + "(" + LISTE + ")", "g");
  // Traités européens et textes constitutionnels anciens. Motif, identifiant, nom. L'ordre compte : les protocoles avant la Convention.
  const EDH = "(?:conv(?:ention)?[\\s.]*(?:e[\\s.]*d[\\s.]*h|cedh)|c[\\s.]?e[\\s.]?d[\\s.]?h|csdh(?:lf)?|cesdh(?:lf)?|conv(?:ention)?[\\s.]+europ(?:eenne)?[\\s.]+(?:de\\s+sauvegarde\\s+)?des\\s+droits\\s+de\\s+l'\\s*homme(?:\\s+et\\s+des\\s+libertes\\s+fondamentales)?|convention\\s+de\\s+sauvegarde(?:\\s+des\\s+droits\\s+de\\s+l'\\s*homme(?:\\s+et\\s+des\\s+libertes\\s+fondamentales)?)?)";
  const DE_EDH = "(?:\\s*,?\\s*(?:(?:de|a)\\s+la\\s+)?" + EDH + ")?";
  const PROT = "prot(?:ocole)?\\.?";
  const TRAITES = [
    ["(?:(?:premier|1er)\\s+" + PROT + "(?:\\s*add(?:itionnel)?\\.?)?|" + PROT + "\\s*add(?:itionnel)?\\.?(?:\\s*n?\\s*[°ºo]?\\s*1(?!\\d))?|" + PROT + "\\s*n?\\s*[°ºo]?\\s*1(?!\\d)|p\\s?1(?!\\d))" + DE_EDH, "p1", "Protocole n° 1 à la Convention européenne des droits de l'homme"],
    ...["4", "6", "7", "12", "13", "16"].map((n) => ["(?:" + PROT + "\\s*(?:add(?:itionnel)?\\.?\\s*)?n?\\s*[°ºo]?\\s*|p\\s?)" + n + "(?!\\d)" + DE_EDH, "p" + n, "Protocole n° " + n + " à la Convention européenne des droits de l'homme"]),
    [EDH, "convedh", "Convention européenne des droits de l'homme"],
    ["t\\.?\\s?f\\.?\\s?u\\.?\\s?e|traite\\s+sur\\s+le\\s+fonctionnement\\s+de\\s+l'\\s*(?:union(?:\\s+europeenne)?|ue)|traite\\s+fue", "tfue", "TFUE"],
    ["t\\.?\\s?u\\.?\\s?e|traite\\s+sur\\s+l'\\s*union\\s+europeenne|traite\\s+(?:sur\\s+l'\\s*)?ue", "tue", "TUE"],
    ["(?:ch)?(?:arte\\s+)?c?dfue|charte\\s+(?:des\\s+droits\\s+fondamentaux(?:\\s+de\\s+l'\\s*(?:union(?:\\s+europeenne)?|ue))?|(?:de\\s+l'\\s*)?ue)|charte(?!\\s+(?:de|du|des|d'|social|constit))", "charte", "Charte des droits fondamentaux de l'Union européenne"],
    ["ddhc|declaration\\s+(?:(?:francaise\\s+)?des\\s+droits(?:\\s+de\\s+l'\\s*homme(?:\\s+et\\s+du\\s+citoyen)?)?(?:\\s*,?\\s*(?:du\\s+26\\s+aout\\s+|de\\s+)?1789)?|de\\s+1789)(?!\\s+(?:universel|de\\s+l'\\s*enfant))", "ddhc", "Déclaration des droits de l'homme et du citoyen de 1789"],
  ];
  // Actes de l'Union gardés d'office sur le Mac : numéro CELEX, nom courant, façons de l'écrire. Les autres se reconnaissent à leur numéro.
  const ACTES = [
    ["32016R0679", "RGPD", "rgpd|gdpr|r\\.g\\.p\\.d|reglement\\s+general\\s+(?:sur\\s+la\\s+protection\\s+des\\s+donnees|de\\s+protection\\s+des\\s+donnees)"],
    ["32008R0593", "Rome I", "rome\\s+(?:i|1)"],
    ["32007R0864", "Rome II", "rome\\s+(?:ii|2)"],
    ["32010R1259", "Rome III", "rome\\s+(?:iii|3)"],
    ["32012R1215", "Bruxelles I bis", "bruxelles\\s+(?:i|1)\\s*bis"],
    ["32001R0044", "Bruxelles I", "bruxelles\\s+(?:i|1)"],
    ["32003R2201", "Bruxelles II bis", "bruxelles\\s+(?:ii|2)\\s*bis"],
    ["32019R1111", "Bruxelles II ter", "bruxelles\\s+(?:ii|2)\\s*ter"],
    ["32022R2065", "DSA", "dsa|digital\\s+services\\s+act|sur\\s+les\\s+services\\s+numeriques"],
    ["32022R1925", "DMA", "dma|digital\\s+markets\\s+act|sur\\s+les\\s+marches\\s+numeriques"],
    ["32024R1689", "règlement IA", "ria|ia\\s+act|ai\\s+act|(?:reglement\\s+|sur\\s+l'\\s*)(?:ia|intelligence\\s+artificielle)"],
    ["32023R2854", "Data Act", "data\\s+act"],
    ["32022R0868", "Data Governance Act", "data\\s+governance\\s+act|dga"],
    ["32023R1114", "MiCA", "mica"],
    ["32022R2554", "DORA", "dora"],
    ["32014R0596", "abus de marché", "sur\\s+les\\s+abus\\s+de\\s+marche|abus\\s+de\\s+marche"],
    ["32004R0139", "concentrations", "sur\\s+les\\s+concentrations|(?:reglement\\s+)concentrations"],
    ["32003R0001"],
    ["32015R0848", "insolvabilité", "(?:reglement\\s+)insolvabilite"],
    ["32012R0650", "successions", "(?:reglement\\s+)successions"],
    ["32014R0910", "eIDAS", "eidas"],
    ["32017R1001", "marque de l'Union", "sur\\s+la\\s+marque\\s+de\\s+l'\\s*union\\s+europeenne"],
    ["32001R2157"],
    ["32017R1129", "prospectus", "(?:reglement\\s+)prospectus"],
    ["32020R1784"],
    ["32020R1783"],
    ["32006R1896"],
    ["32007R0861"],
    ["32009R0004", "obligations alimentaires", "(?:reglement\\s+)(?:obligations\\s+)?aliments|(?:reglement\\s+)obligations\\s+alimentaires"],
    ["32016R1103", "régimes matrimoniaux", "(?:reglement\\s+)regimes\\s+matrimoniaux"],
    ["32022R2560"],
    ["32000L0031", "commerce électronique", "(?:directive\\s+)(?:sur\\s+le\\s+)?(?:commerce\\s+electronique|e-commerce)"],
    ["31993L0013", "clauses abusives", "(?:directive\\s+)(?:sur\\s+les\\s+)?clauses\\s+abusives"],
    ["31985L0374"],
    ["32024L2853"],
    ["32005L0029", "pratiques commerciales déloyales", "(?:directive\\s+)(?:sur\\s+les\\s+)?pratiques\\s+commerciales\\s+deloyales"],
    ["32011L0083", "droits des consommateurs", "(?:directive\\s+)(?:sur\\s+les\\s+|relative\\s+aux\\s+)?droits\\s+des\\s+consommateurs"],
    ["32006L0123", "services", "(?:directive\\s+)services(?!\\s+(?:de|numeriques|medias))"],
    ["32019L0771"],
    ["32019L0770"],
    ["32022L2555", "NIS 2", "nis\\s*2"],
    ["32016L0680", "police-justice", "(?:directive\\s+)police[\\s-]+justice"],
    ["32019L0790", "DAMUN", "damun"],
    ["32016L0943", "secrets d'affaires", "(?:directive\\s+)(?:sur\\s+les?\\s+)?secrets?\\s+d(?:'|es\\s+)\\s*affaires"],
    ["32019L1937", "lanceurs d'alerte", "(?:directive\\s+)lanceurs\\s+d'\\s*alerte"],
    ["32022L2464", "CSRD", "csrd"],
    ["32024L1760", "devoir de vigilance", "cs3d|csddd|(?:directive\\s+)(?:sur\\s+le\\s+)?devoir\\s+de\\s+vigilance"],
    ["32003L0088", "temps de travail", "(?:directive\\s+)temps\\s+de\\s+travail"],
    ["31996L0071", "détachement", "(?:directive\\s+)detachement"],
    ["32019L1023", "restructuration et insolvabilité", "(?:directive\\s+)(?:restructuration(?:\\s+et\\s+insolvabilite)?|insolvabilite)"],
    ["32014L0104"],
    ["32015L2366", "DSP 2", "dsp\\s*2"],
    ["32014L0065", "MIF 2", "mifi?d?\\s*(?:2|ii)"],
    ["32004L0025", "OPA", "(?:directive\\s+)opa"],
    ["32017L1132"],
    ["32000L0078"],
    ["32000L0043"],
    ["32001L0023"],
    ["31998L0059", "licenciements collectifs", "(?:directive\\s+)licenciements\\s+collectifs"],
    ["32020L1828", "actions représentatives", "(?:directive\\s+)actions\\s+representatives"],
    ["32008L0048"],
    ["32023L2225"],
    ["32014L0017"],
    ["32015L2302", "voyages à forfait", "(?:directive\\s+)voyages\\s+a\\s+forfait"],
    ["32011L0007", "retards de paiement", "(?:directive\\s+)retards?\\s+de\\s+paiement"],
    ["32004L0038"],
    ["32001L0029"],
    ["32002L0058", "ePrivacy", "e-?privacy|(?:directive\\s+)vie\\s+privee(?:\\s+et\\s+communications\\s+electroniques)?"],
    ["32014L0024"],
    ["32002F0584", "mandat d'arrêt européen", "(?:decision-cadre\\s+)(?:sur\\s+le\\s+)?mandat\\s+d'\\s*arret\\s+europeen"],
    ["32006L0054"],
    ["31999L0044"],
    ["31999L0070"],
    ["32002L0014"],
  ];
  // Numéro CELEX : 3, année, lettre (R règlement, L directive, D décision, F décision-cadre), numéro sur quatre chiffres.
  function acte(genre, n, a, b, sigle) {
    const an = (x) => (x.length === 2 ? 1900 + Number(x) : Number(x)), plausible = (x) => (x.length === 2 && x >= "52") || (x.length === 4 && x >= "1952" && x <= "2099");
    const lettre = /^regl/.test(genre) ? "R" : /^dir/.test(genre) ? "L" : /cadre/.test(genre) ? "F" : "D";
    // Un règlement s'écrit « n° 1215/2012 » jusqu'en 2014 et « 2016/679 » depuis 2015 ; les directives ont toujours l'année en tête.
    const anneeEnTete = lettre !== "R" || (!n && a.length === 4 && a >= "2015" && a <= "2099") || !plausible(b);
    const [annee, num] = anneeEnTete ? [a, b] : [b, a];
    if (!plausible(annee) || Number(num) < 1) return null;
    const y = an(annee), s = (sigle || (lettre === "F" ? "jai" : y >= 2010 ? "ue" : y >= 1994 ? "ce" : "cee")).toUpperCase(), celex = "3" + y + lettre + num.padStart(4, "0");
    const mot = { R: "règlement", L: "directive", F: "décision-cadre", D: "décision" }[lettre];
    const connu = ACTES.find((x) => x[0] === celex);
    const nom = (y >= 2015 ? mot + " (" + s + ") " + y + "/" + Number(num) : lettre === "R" ? mot + " (" + s + ") n° " + Number(num) + "/" + annee : mot + " " + annee + "/" + Number(num) + "/" + s) + (connu && connu[1] ? " (" + connu[1] + ")" : "");
    return { nature: "traite", code: "ue:" + celex, nomCode: nom };
  }
  const acteConnu = (celex) => { const [, y, l, n] = /^3(\d{4})(.)(\d{4})$/.exec(celex), num = String(Number(n)), court = l === "L" && y < "1999" ? y.slice(2) : y; return acte({ R: "regl", L: "dir", F: "cadre" }[l], "", ...(l === "R" && y < "2015" ? [num, y] : [court, num])); };
  const NUM_ACTE = "(regl(?:ements?)?|dir(?:ectives?)?|decisions?-cadre|decisions?(?=[^/]{0,12}/\\d{1,4}/|\\s*\\())(?![a-z])[\\s.]*(?:(?:d'\\s*execution|delegue)e?\\s+)?(?:\\(?(ue|cee?|euratom|jai)(?:\\s*,\\s*euratom)?(?![a-z])\\)?\\s*)?(n\\s?[°ºo]s?\\s*)?(\\d{1,4})\\s?/\\s?(\\d{1,4})(?![\\d/]*\\d)(?:\\s?/\\s?(ue|cee?|jai|euratom)(?![a-z]))?";
  // Entre l'acte et son article : « du Parlement européen et du Conseil du 25 octobre 2011 ».
  const AUTEURS = "(?:\\s*,?\\s*(?:du|de\\s+la)\\s+(?:parlement(?:\\s+europeen)?\\s+et\\s+du\\s+conseil|conseil|commission))?(?:\\s*,?\\s*(?:du|en\\s+date\\s+du)\\s+" + DATE + ")?";
  const SURNOM_ACTE = "(?:(?:reglement|directive)s?\\s+(?:(?:europeenn?e?|dite?)\\s+)?[«“\"]?\\s*)?(?:" + ACTES.map((x) => "(" + (x[2] || "(?!)").replace(/^\(\?:(directive|reglement|decision-cadre)\\s\+\)/, '(?:$1\\s+[«“"]?\\s*)') + ")").join("|") + ")(?![a-z0-9])(?:\\s*[»”\"])?";
  const ACTE = "(?:" + NUM_ACTE + AUTEURS + "|" + SURNOM_ACTE + ")";
  const NB_ACTE = 6 + ACTES.length;
  // Groupes d'ACTE à partir de m[i].
  function acteDuMatch(m, i) {
    if (m[i]) return acte(m[i], m[i + 2], m[i + 3], m[i + 4], m[i + 1] || m[i + 5]);
    const k = ACTES.findIndex((_, j) => m[i + 6 + j] !== undefined);
    return k < 0 ? null : acteConnu(ACTES[k][0]);
  }
  const RE_ACTE_ICI = new RegExp("^" + LIEN_CODE + ACTE);
  const RE_ACTE_INV = new RegExp("\\b" + ACTE + "[\\s,:(-]*" + ART + "(" + LISTE + ")", "g");
  const TRAITE = "(?:" + TRAITES.map((x) => "(" + x[0] + ")").join("|") + ")" + FIN;
  const RE_TRAITE_ICI = new RegExp("^" + LIEN_CODE + TRAITE);
  const RE_TRAITE_INV = new RegExp("\\b" + TRAITE + "[\\s,:(-]*" + ART + "(" + LISTE + ")", "g");
  const traiteDuMatch = (m) => { const x = TRAITES[m.slice(1).findIndex((g) => g !== undefined)]; return { nature: "traite", code: "traite:" + x[1], nomCode: x[2] }; };
  // Le Préambule de 1946 se cite par alinéa, mais beaucoup écrivent « article ».
  const ALINEA = "(?:(?:al(?:inea)?s?|art(?:icle)?s?)[\\s.]*(\\d{1,2}|premier(?![a-z]))(?:er|e|eme)?|(\\d{1,2})\\s*(?:er|e|eme)?\\s+al(?:inea)?)(?![a-z0-9])\\.?";
  const PREAMBULE = "preambule(?:\\s+(?:de\\s+(?:la\\s+)?constitution\\s+)?(?:du\\s+27\\s+octobre\\s+|de\\s+)1946)";
  const PERSO_PREAMBULE = PERSO.preambules.length ? "(?:" + PERSO.preambules.join("|") + ")" + FIN : null;
  // Le texte entier, sans alinéa : « le Préambule de 1946 », ou l'abréviation choisie pour lui.
  const RE_PREAMBULE_ENTIER = new RegExp((PERSO_PREAMBULE ? PERSO_PREAMBULE + "|" : "") + PREAMBULE + FIN, "g");
  const RE_PERSO_PREAMBULE = PERSO_PREAMBULE && new RegExp(ALINEA + "\\s*,?\\s*(?:du\\s+|de\\s+la\\s+|de\\s+l'\\s*)?" + PERSO_PREAMBULE + "|" + PERSO_PREAMBULE + "[\\s,(]*" + ALINEA, "g");
  const RE_PREAMBULE = new RegExp(ALINEA + "\\s*,?\\s*(?:du\\s+)?preambule(?:\\s+(?:de\\s+(?:la\\s+)?constitution\\s+)?(?:du\\s+27\\s+octobre\\s+|de\\s+)1946)?(?!\\s+(?:de|du)\\s)|" + PREAMBULE + "[\\s,(]*" + ALINEA, "g");
  const PERSO_TEXTE = PERSO.textes.length ? "(?:" + PERSO.textes.map((p) => "(" + p.motif + ")").join("|") + ")" + FIN : null;
  const RE_PERSO_ICI = PERSO_TEXTE && new RegExp("^" + LIEN_CODE + PERSO_TEXTE);
  const RE_PERSO_INV = PERSO_TEXTE && new RegExp(PERSO_TEXTE + "[\\s,:(-]*" + ART + "(" + LISTE + ")", "g");
  const RE_HORS_ICI = new RegExp("^" + LIEN + "(" + HORS_CODE + ")(?![a-z])");

  const POURVOI = "\\d{2}\\s?-\\s?\\d{2}[.\\s]?\\d{3}(?!\\d)";
  const RANG = "(?:premiere|deuxieme|troisieme|[123]\\s*(?:re|ere|e|eme|°))";
  const CH = "(?:ch(?:ambre)?[\\s.]*)";
  // En toutes lettres, « chambre » est exigé : « la société commerciale du 3 mai » n'est pas un arrêt.
  const ENTIERE = "(?:assemblee\\s+pleniere|chambre\\s+mixte|" + RANG + "\\s*chambre\\s+civile|chambre\\s+(?:civile(?:\\s+[123](?!\\d))?|commerciale(?:[\\s,]*financiere\\s+et\\s+economique)?|sociale|criminelle|des\\s+requetes)|chambres\\s+reunies)(?![a-z])";
  // « 1CIV », « 3 Civ. » : beaucoup omettent le « re » ou le « e ».
  const ABREGEE =
    "(?:" + PERSO.chambres.map((p) => p.motif + "(?![a-z0-9])|").join("") + "[123]\\s?civ|ass[\\s.]*plen(?:iere)?|ch(?:ambres)?[\\s.]*reun(?:ies)?|ch(?:ambre)?[\\s.]*mixte|" + RANG + "\\s*" + CH + "?civ(?:ile)?|" +
    CH + "?(?:civ[\\s.,]*[123](?!\\d)(?:\\s*(?:re|ere|e|eme|°))?|civ|com|soc|crim|req))(?![a-z])\\.?";
  const FORMATION = "(?:" + ENTIERE + "|" + ABREGEE + ")";
  const COUR = "(?:" + PERSO.juges.filter((p) => p.juge === "CASS").map((p) => p.motif + "|").join("") + "cass|c[\\s.]*cass|cour\\s+de\\s+cassation)(?![a-z])[\\s.,]*";
  // « FS-P+B », « F-D », « P+B+R+I » : mentions de diffusion entre la date et le numéro.
  const DIFFUSION = "(?:[\\s.,;(]*(?:f[sp]?|p|b|d|i|r)(?:\\s*[-+]\\s*[a-z])*(?![a-z])\\)?)?";
  const RE_ARRET = new RegExp("(?:" + COUR + "(" + FORMATION + ")?[\\s.,;(]*(?:du\\s+)?|(" + ENTIERE + "[\\s.,;(]*(?:du\\s+)?|" + ABREGEE + "[\\s.,;(]*))(" + DATE + ")(?:" + DIFFUSION + "[\\s.,;(]*(?:pourvoi\\s*)?(?:n[°o.]?s?\\s*)?(" + POURVOI + "))?", "g");
  // Rang placé devant « cass. », ou nom de l'affaire avant la date : « 3ème cass. ERDF 28 janvier 2015 », « Civ. 3e, ERDF, 28 janvier 2015 ».
  const RE_ARRET_NOMME = new RegExp("((" + RANG + ")\\s*(?:ch(?:ambre)?[\\s.]*)?" + COUR + "(?:civ(?:ile)?(?![a-z])\\.?)?|" + COUR + "(" + FORMATION + ")?|(" + FORMATION + "))([\\s.,;:(]*(?:c\\.\\s+|[«\"'“”]*[^\\s.,;:()«»\"“”]+[»\"“”]*[\\s,()]+){0,7}?)(?:du\\s+)?(" + DATE + ")(?:" + DIFFUSION + "[\\s.,;(]*(?:pourvoi\\s*)?(?:n[°o.]?s?\\s*)?(" + POURVOI + "))?", "g");
  const RE_RANG_AVANT = new RegExp("(?:^|[^a-z0-9])(" + RANG + ")\\s*(?:ch(?:ambre)?[\\s.]*)?$");
  const RE_POURVOI = new RegExp("(?:pourvoi\\s*)?n[°o]s?\\s*(" + POURVOI + ")", "g");

  // Grands arrêts connus par leur nom. Pour en ajouter : motif sans accents, nom, formation, date, pourvoi.
  // L'application compare la date avec celle de la base et prévient si elles diffèrent.
  const NOMS = [
    ...PERSO.noms,
    ["perruche", "Perruche", "Assemblée plénière", "17 nov. 2000", "99-13.701"],
    ["myr\\s?'?ho|boot\\s?'?shop", "Boot shop (Myr'ho)", "Assemblée plénière", "6 oct. 2006", "05-13.255"],
    ["(?:sucriere\\s+(?:de\\s+)?)?bois[\\s-]*rouge", "Bois-Rouge", "Assemblée plénière", "13 janv. 2020", "17-19.963"],
    ["chronopost", "Chronopost", "Chambre commerciale", "22 oct. 1996", "93-18.632"],
    ["faurecia", "Faurecia", "Chambre commerciale", "29 juin 2010", "09-11.841"],
    ["baldus", "Baldus", "1re chambre civile", "3 mai 2000", "98-11.381"],
    ["poussin", "Poussin", "1re chambre civile", "22 févr. 1978", "76-11.551"],
    ["cruz", "Cruz", "3e chambre civile", "15 déc. 1993", "91-10.199"],
    ["manoukian", "Manoukian", "Chambre commerciale", "26 nov. 2003", "00-10.243"],
    ["marechaux", "Les Maréchaux", "Chambre commerciale", "10 juill. 2007", "06-14.768"],
    ["huard", "Huard", "Chambre commerciale", "3 nov. 1992", "90-18.547"],
    ["point\\s+club\\s+video", "Point Club Vidéo", "1re chambre civile", "3 juill. 1996", "94-14.800"],
    ["besse", "Besse", "Assemblée plénière", "12 juill. 1991", "90-13.602"],
    ["costedoat", "Costedoat", "Assemblée plénière", "25 févr. 2000", "97-17.378"],
    ["cousin", "Cousin", "Assemblée plénière", "14 déc. 2001", "00-82.066"],
    ["blieck", "Blieck", "Assemblée plénière", "29 mars 1991", "89-15.231"],
    ["bertrand", "Bertrand", "2e chambre civile", "19 févr. 1997", "94-21.111"],
    ["levert", "Levert", "2e chambre civile", "10 mai 2001", "99-11.287"],
    ["desmares", "Desmares", "2e chambre civile", "21 juill. 1982", "81-12.850"],
    ["derguini", "Derguini", "Assemblée plénière", "9 mai 1984", "80-93.481"],
    ["lemaire", "Lemaire", "Assemblée plénière", "9 mai 1984", "80-93.031"],
    ["fullenwarth", "Fullenwarth", "Assemblée plénière", "9 mai 1984", "79-16.612"],
    ["gabillet", "Gabillet", "Assemblée plénière", "9 mai 1984", "80-14.994"],
    ["dangereux", "Dangereux", "Chambre mixte", "27 févr. 1970", "68-10.276"],
    ["cesareo", "Cesareo", "Assemblée plénière", "7 juill. 2006", "04-10.672"],
    ["(?:cafes?\\s+)?jacques\\s+vabres?", "Jacques Vabre", "Chambre mixte", "24 mai 1975", "73-13.556"],
    ["fraisse", "Fraisse", "Assemblée plénière", "2 juin 2000", "99-60.274"],
    ["baby[\\s-]*loup", "Baby-Loup", "Assemblée plénière", "25 juin 2014", "13-28.369"],
    ["nikon", "Nikon", "Chambre sociale", "2 oct. 2001", "99-42.942"],
    ["ponsolle", "Ponsolle", "Chambre sociale", "29 oct. 1996", "92-43.680"],
    ["raquin", "Raquin", "Chambre sociale", "8 oct. 1987", "84-41.902"],
    ["expovit", "Expovit", "Chambre sociale", "20 nov. 1991", "89-44.605"],
    ["take\\s+eat\\s+easy", "Take Eat Easy", "Chambre sociale", "28 nov. 2018", "17-20.079"],
    ["uber", "Uber", "Chambre sociale", "4 mars 2020", "19-13.316"],
    ["rozenblum", "Rozenblum", "Chambre criminelle", "4 févr. 1985", "84-91.581"],
    // Juridictions administratives : le dernier champ précise laquelle.
    ["blanco", "Blanco", undefined, "8 févr. 1873", "12", "TC"], ["bac\\s+d'\\s*eloka", "Bac d'Eloka", undefined, "22 janv. 1921", "706", "TC"],
    ["nicolo", "Nicolo", "Assemblée", "20 oct. 1989", "108243", "CE"], ["perreux", "Perreux", "Assemblée", "30 oct. 2009", "298348", "CE"],
    ["jamart", "Jamart", "Section", "7 févr. 1936", "43321", "CE"], ["benjamin", "Benjamin", undefined, "19 mai 1933", "17413", "CE"],
    ["(?:dame\\s+)?lamotte", "Dame Lamotte", "Assemblée", "17 févr. 1950", "86949", "CE"], ["barel", "Barel", "Assemblée", "28 mai 1954", "28238", "CE"],
    ["(?:commune\\s+de\\s+)?morsang[\\s-]*sur[\\s-]*orge", "Commune de Morsang-sur-Orge", "Assemblée", "27 oct. 1995", "136727", "CE"],
    ["ville\\s+nouvelle\\s+est", "Ville Nouvelle Est", "Assemblée", "28 mai 1971", "78825", "CE"], ["sarran", "Sarran", "Assemblée", "30 oct. 1998", "200286", "CE"],
    ["(?:societe\\s+)?arcelor", "Arcelor", "Assemblée", "8 févr. 2007", "287110", "CE"], ["gardedieu", "Gardedieu", "Assemblée", "8 févr. 2007", "279522", "CE"],
    ["danthony", "Danthony", "Assemblée", "23 déc. 2011", "335033", "CE"], ["ternon", "Ternon", "Assemblée", "26 oct. 2001", "197018", "CE"],
    ["(?:societe\\s+)?kpmg", "KPMG", "Assemblée", "24 mars 2006", "288460", "CE"], ["(?:departement\\s+(?:de|du)\\s+)?tarn[\\s-]*et[\\s-]*garonne", "Tarn-et-Garonne", "Assemblée", "4 avr. 2014", "358994", "CE"],
    ["terrier", "Terrier", undefined, "6 févr. 1903", "7496", "CE"], ["cadot", "Cadot", undefined, "13 déc. 1889", "66145", "CE"],
    ["(?:gaz\\s+de\\s+bordeaux|compagnie\\s+generale\\s+d'\\s*eclairage\\s+de\\s+bordeaux)", "Gaz de Bordeaux", undefined, "30 mars 1916", "59928", "CE"],
    ["canal,?\\s+robin(?:\\s+et\\s+godot)?", "Canal, Robin et Godot", "Assemblée", "19 oct. 1962", "58502", "CE"], ["(?:societe\\s+)?(?:les\\s+)?films\\s+lutetia", "Films Lutetia", "Section", "18 déc. 1959", "36385", "CE"],
    ["alitalia", "Alitalia", "Assemblée", "3 févr. 1989", "74052", "CE"], ["heyries", "Heyriès", undefined, "28 juin 1918", "63412", "CE"], ["(?:dames\\s+)?dol\\s+et\\s+laurent", "Dol et Laurent", undefined, "28 févr. 1919", "61593", "CE"],
    // Sans pourvoi : trop anciens pour en avoir un.
    ["caquelard", "Caquelard", "Chambre des requêtes", "13 févr. 1834"],
    ["(?:canal\\s+de\\s+)?craponne", "Canal de Craponne", "Chambre civile", "6 mars 1876"],
    ["jand\\s?'?\\s?heur", "Jand'heur", "Chambres réunies", "13 févr. 1930"],
    ["mercier", "Mercier", "Chambre civile", "20 mai 1936"],
    ["clement[\\s-]*bayard", "Clément-Bayard", "Chambre des requêtes", "3 août 1915"],
    ["franck", "Franck", "Chambres réunies", "2 déc. 1941"],
    ["erdf", "ERDF", "3e chambre civile", "28 janv. 2015", "14-10.013"],
    ["vilgrain", "Vilgrain", "Chambre commerciale", "27 févr. 1996", "94-11.241"],
    // Cour de justice de l'Union, puis Cour européenne des droits de l'homme.
    ["costa(?:\\s+c(?:\\.|\\s?/|ontre)\\s*e\\.?n\\.?e\\.?l)?", "Costa c. ENEL", undefined, "15 juill. 1964", "6/64", "CJUE"],
    ["van\\s+gend(?:\\s+en\\s+loos|\\s*(?:&|et)\\s*loos)?", "Van Gend en Loos", undefined, "5 févr. 1963", "26/62", "CJUE"],
    ["cassis\\s+de\\s+dijon", "Cassis de Dijon", undefined, "20 févr. 1979", "120/78", "CJUE"],
    ["dassonville", "Dassonville", undefined, "11 juill. 1974", "8/74", "CJUE"],
    ["simmenthal", "Simmenthal", undefined, "9 mars 1978", "106/77", "CJUE"],
    ["francovich", "Francovich", undefined, "19 nov. 1991", "C-6/90", "CJUE"],
    ["keck(?:\\s+et\\s+mithouard)?", "Keck et Mithouard", undefined, "24 nov. 1993", "C-267/91", "CJUE"],
    ["bosman", "Bosman", undefined, "15 déc. 1995", "C-415/93", "CJUE"],
    ["van\\s+duyn", "Van Duyn", undefined, "4 déc. 1974", "41/74", "CJUE"],
    ["internationale\\s+handelsgesellschaft", "Internationale Handelsgesellschaft", undefined, "17 déc. 1970", "11/70", "CJUE"],
    ["marleasing", "Marleasing", undefined, "13 nov. 1990", "C-106/89", "CJUE"],
    ["foto-?\\s?frost", "Foto-Frost", undefined, "22 oct. 1987", "314/85", "CJUE"],
    ["cilfit", "Cilfit", undefined, "6 oct. 1982", "283/81", "CJUE"],
    ["factortame", "Factortame", undefined, "19 juin 1990", "C-213/89", "CJUE"],
    ["brasserie\\s+du\\s+pecheur", "Brasserie du pêcheur", undefined, "5 mars 1996", "C-46/93", "CJUE"],
    ["kobler", "Köbler", undefined, "30 sept. 2003", "C-224/01", "CJUE"],
    ["mangold", "Mangold", undefined, "22 nov. 2005", "C-144/04", "CJUE"],
    ["viking(?:\\s+line)?", "Viking", undefined, "11 déc. 2007", "C-438/05", "CJUE"],
    ["schrems\\s+i(?!i)", "Schrems I", undefined, "6 oct. 2015", "C-362/14", "CJUE"],
    ["schrems\\s+(?:ii|2)", "Schrems II", undefined, "16 juill. 2020", "C-311/18", "CJUE"],
    ["google\\s+spain", "Google Spain", undefined, "13 mai 2014", "C-131/12", "CJUE"],
    ["kadi", "Kadi", undefined, "3 sept. 2008", "C-402/05", "CJUE"],
    ["grzelczyk", "Grzelczyk", undefined, "20 sept. 2001", "C-184/99", "CJUE"],
    ["ruiz\\s+zambrano", "Ruiz Zambrano", undefined, "8 mars 2011", "C-34/09", "CJUE"],
    ["centros", "Centros", undefined, "9 mars 1999", "C-212/97", "CJUE"],
    ["uberseering", "Überseering", undefined, "5 nov. 2002", "C-208/00", "CJUE"],
    ["owusu", "Owusu", undefined, "1er mars 2005", "C-281/02", "CJUE"],
    ["oceano(?:\\s+grupo)?", "Océano Grupo", undefined, "27 juin 2000", "C-240/98", "CJUE"],
    ["faccini(?:\\s+dori)?", "Faccini Dori", undefined, "14 juill. 1994", "C-91/92", "CJUE"],
    ["melloni", "Melloni", undefined, "26 févr. 2013", "C-399/11", "CJUE"],
    ["marckx", "Marckx", undefined, "13 juin 1979", "6833/74", "CEDH"],
    ["golder", "Golder", undefined, "21 févr. 1975", "4451/70", "CEDH"],
    ["airey", "Airey", undefined, "9 oct. 1979", "6289/73", "CEDH"],
    ["handyside", "Handyside", undefined, "7 déc. 1976", "5493/72", "CEDH"],
    ["dudgeon", "Dudgeon", undefined, "22 oct. 1981", "7525/76", "CEDH"],
    ["soering", "Soering", undefined, "7 juill. 1989", "14038/88", "CEDH"],
    ["kruslin", "Kruslin", undefined, "24 avr. 1990", "11801/85", "CEDH"],
    ["mazurek", "Mazurek", undefined, "1er févr. 2000", "34406/97", "CEDH"],
    ["fabris", "Fabris", undefined, "7 févr. 2013", "16574/08", "CEDH"],
    ["mennesson", "Mennesson", undefined, "26 juin 2014", "65192/11", "CEDH"],
    ["medvedyev", "Medvedyev", undefined, "29 mars 2010", "3394/03", "CEDH"],
    ["brusco", "Brusco", undefined, "14 oct. 2010", "1466/07", "CEDH"],
    ["kress", "Kress", undefined, "7 juin 2001", "39594/98", "CEDH"],
    ["salduz", "Salduz", undefined, "27 nov. 2008", "36391/02", "CEDH"],
    ["dayanan", "Dayanan", undefined, "13 oct. 2009", "7377/03", "CEDH"],
    ["draon", "Draon", undefined, "6 oct. 2005", "1513/03", "CEDH"],
    ["hurbain", "Hurbain", undefined, "4 juill. 2023", "57292/16", "CEDH"],
    ["zielinski", "Zielinski", undefined, "28 oct. 1999", "24846/94", "CEDH"],
    ["selmouni", "Selmouni", undefined, "28 juill. 1999", "25803/94", "CEDH"],
    ["lingens", "Lingens", undefined, "8 juill. 1986", "9815/82", "CEDH"],
    ["bosphorus", "Bosphorus", undefined, "30 juin 2005", "45036/98", "CEDH"],
    ["pretty", "Pretty", undefined, "29 avr. 2002", "2346/02", "CEDH"],
    ["von\\s+hannover", "Von Hannover", undefined, "24 juin 2004", "59320/00", "CEDH"],
  ];
  const UN_NOM = "(?:" + NOMS.map((n) => n[0]).join("|") + ")(?![a-z])";
  // « arrêt Perruche », « jurisprudences Blieck et Bertrand » : le nom seul serait trop ambigu (Bertrand, Uber…).
  const RE_NOMS = new RegExp("(?:arrets?|jurisprudences?|affaires?|aff\\.|solutions?)\\s+(?:dits?\\s+)?(?:l[ae]s?\\s+|du\\s+|de\\s+(?:la\\s+)?)?[«\"'\\s]*(" + UN_NOM + "(?:\\s*(?:,|et|puis|/)\\s*" + UN_NOM + ")*)", "g");
  // « arrêt du 6 octobre 2006 », « arrêt Dupont, rendu le 6 octobre 2006 ».
  // Conseil d'État, Tribunal des conflits, cours administratives d'appel, Conseil constitutionnel. Les sigles doivent être en majuscules.
  const persoJuge = (j) => PERSO.juges.filter((p) => p.juge === j).map((p) => p.motif + "|").join("");
  const RE_JUGE = new RegExp("(?:(" + persoJuge("CE") + "conseil\\s+d'\\s*etat|cons[\\s.]*d'\\s*etat|c\\.\\s?e\\.|ce)|(" + persoJuge("TC") + "tribunal\\s+des\\s+conflits|trib[\\s.]*(?:des\\s+)?confl(?:its)?|t[\\s.]*confl|t\\.\\s?c\\.|tc)|(" + persoJuge("CAA") + "cour\\s+administrative\\s+d'\\s*appel|c\\.?a\\.?a)|(" + persoJuge("CC") + "conseil\\s+constitutionnel|cons[\\s.]*const|c\\.\\s?c\\.|cc))(?![a-z0-9])\\.?", "g");
  const compact = (x) => x.replace(/[\s.]/g, "");
  const JUGES = ["CE", "TC", "CAA", "CC"];
  const NUM_CC = "(\\d{2,4}\\s?-\\s?\\d{1,4})(?:\\s?/\\s?\\d{1,4})*\\s*(dc|qpc|lp|rip)(?![a-z])";
  const NUM_JUGE = {
    CE: "(?:n[°ºo.]?s?\\s*|req[\\s.]*(?:n[°ºo]\\s*)?)?(\\d{5,6}|\\d{2,3}[.\\s]\\d{3})(?![\\d/-])", TC: "(?:n[°ºo.]?s?\\s*|req[\\s.]*(?:n[°ºo]\\s*)?)(?:c\\s?)?(\\d{4,5})(?![\\d/-])",
    CAA: "(?:n[°ºo.]?s?\\s*)?(\\d{2}\\s?(?:pa|ly|nt|bx|nc|ma|da|ve|tl)\\s?\\d{5})(?!\\d)", CC: "(?:decisions?\\s+)?(?:n[°ºo.]?s?\\s*)?" + NUM_CC,
  };
  const VILLE = /(?:^|[^a-z])(paris|lyon|nantes|bordeaux|nancy|marseille|douai|versailles|toulouse)(?![a-z])/;
  // Entre la juridiction, la date et le numéro : des noms propres ou l'un de ces mots, sinon c'est une phrase ordinaire.
  const MOTS_ENTRE = new Set(("ass assemblee plen pleniere sect section sous ss ssr chambre chambres ch reunies reuni ref referes refere juge des du de la les l d et avis ord ordonnance arret arrets " +
    "decision decisions dans un une rendu rendue en date le c autres autre contentieux formation speciale jugeant seule req n no nos eme e er ere re qpc dc statuant requete contre").split(" "));
  // `souple` : après la date et devant « n° », le nom des parties peut contenir des mots ordinaires.
  function entreDeux(brut, souple) {
    if (/[;¤]/.test(brut)) return false;
    for (const m of plier(brut).matchAll(/[a-z0-9]+/g)) {
      const majuscule = /[\p{Lu}\d]/u.test(brut[m.index]);
      if (/^(cass|civ|crim|soc|com|cjue|cjce|cedh|ce|tc|caa|cc|ca|cour|conseil|tribunal|loi|code|article|art|decret|directive|reglement)$/.test(m[0])) return false;
      const mot = brut.substr(m.index, m[0].length);
      if (!souple && !majuscule && mot !== "à" && (!MOTS_ENTRE.has(m[0]) || /é$/.test(mot) && m[0] === "juge")) return false;
    }
    return true;
  }
  const RE_VERBE = /(?:^|\s)(?:a|ont|est|sont|juge|casse|rejette|decide|depuis|avant|apres|le)(?:\s|$)/;
  const AUTRE_JUGE = /appel|conseil|\betat\b|\bca\b|\bce\b|\bcaa\b|\bcjue\b|\bcjce\b|\bcedh\b|tribunal|constitutionnel|\btc\b|\btj\b|\bcc\b|europeenne|justice|ministeriel|prefectoral/;
  const RE_ARRET_DATE = new RegExp("arrets?((?:\\s+[^\\s.,;()]+){0,5}?)\\s*,?\\s*(?:rendus?\\s+|en\\s+date\\s+)?(?:du|le)\\s+(" + DATE + ")", "g");

  // Qui a rendu « l'arrêt du 21 janvier 2021 » ? C'est souvent écrit un peu avant ou après.
  const RE_QUI = new RegExp("(cours?\\s+administratives?\\s+d'\\s*appel)|(tribunal\\s+des\\s+conflits)|(cours?\\s+d'\\s*(?:appel|assises)|cour\\s+de\\s+(?:renvoi|justice\\s+de\\s+la\\s+republique)|cour\\s+supreme|cour\\s+des\\s+comptes|" +
    "juridictions?\\s+de\\s+renvoi|tribuna(?:l|ux)(?![a-z])|conseils?\\s+de\\s+prud|juges?\\s+du\\s+fond)|(conseil\\s+d'\\s*etat)|(conseil\\s+constitutionnel)|(cour\\s+de\\s+cassation)|(" + ENTIERE + ")(?![a-z])|" +
    "(cour\\s+de\\s+justice|(?:cjue|cjce)(?![a-z]))|(cour\\s+europeenne|cour\\s*edh(?![a-z])|cedh(?![a-z]))", "g");
  const QUI = [null, "CAA", "TC", "autre", "CE", "CC", "CASS", "CASS", "CJUE", "CEDH"];
  function lireQui(m, suite) {
    const i = QUI.findIndex((_, k) => k > 0 && m[k] !== undefined);
    // « la chambre sociale de la cour d'appel de Rennes ».
    if (i === 7 && /^\s*(?:de\s+la\s+|,\s*)?cour\s+d'\s*appel/.test(suite)) return { juge: "autre" };
    return { juge: QUI[i], formation: i === 7 ? nomFormation(m[7]) : undefined };
  }
  // `dedans` : ce qui sépare « arrêt » de sa date.
  function quiARendu(t, debut, fin, dedans) {
    const chercher = (s) => Array.from(s.matchAll(RE_QUI)).map((m) => {
      // « l'article 6 CEDH » : la Convention, et non la Cour.
      if (m[9] === "cedh" && RE_CONVENTION.test(s.slice(0, m.index))) { m[3] = m[9]; m[9] = undefined; }
      return m;
    });
    let l = chercher(dedans);
    if (l.length) return lireQui(l[0], dedans.slice(l[0].index + l[0][0].length));
    // Après la date, dans la même phrase et sans aller jusqu'à une autre décision.
    const apres = t.slice(fin, fin + 170).split(/[;¤]|\.\s|(?:^|[^a-z])(?:arrets?|decisions?|jugements?)(?![a-z])/)[0];
    for (const m of chercher(apres)) if (/(?:(?:^|[^a-z])(?:par|de|du|devant)\s+|,\s*|\(\s*)(?:la\s+|le\s+|l'\s*)?$/.test(apres.slice(0, m.index))) return lireQui(m, apres.slice(m.index + m[0].length));
    const avant = t.slice(Math.max(0, debut - 140), debut).split(/[;¤]|\.\s+(?=[a-z]{3})|(?:^|[^a-z])(?:arrets?|decisions?|jugements?)(?![a-z])/).pop();
    // « casse et annule l'arrêt », « pourvoi formé contre l'arrêt » : c'est celui des juges du fond.
    if (/(?:^|[^a-z])(?:casse|annule|infirme|confirme|contre)(?![a-z])[^.]*$/.test(avant)) return { juge: "autre" };
    l = chercher(avant);
    const d = l[l.length - 1];
    return d && avant.length - d.index - d[0].length < 70 ? lireQui(d, avant.slice(d.index + d[0].length)) : null;
  }

  // Cour de justice et Tribunal de l'Union, Cour européenne des droits de l'homme.
  const RE_CONVENTION = new RegExp("(?:" + ART + LISTE + LIEN + "|(?:art(?:icles?)?[\\s.]*\\d[^;()]{0,30}|sens|violation|regard|application|protocole[^;,()]{0,30})\\s+(?:de\\s+)?(?:la\\s+)?)$");
  const RE_EUROPE = new RegExp("(" + persoJuge("CJUE") + "cour\\s+de\\s+justice(?!\\s+de\\s+la\\s+republique)(?:\\s+(?:de\\s+l'\\s*(?:union(?:\\s+europeenne)?|ue)|des\\s+(?:communautes(?:\\s+europeennes?)?|ce)))?|c\\.?\\s?j\\.?\\s?(?:u|c)\\.?\\s?e|" +
    "(?:tribunal|trib\\.?)\\s+(?:de\\s+premiere\\s+instance\\s+)?(?:de\\s+l'\\s*(?:union(?:\\s+europeenne)?|ue)|des\\s+communautes(?:\\s+europeennes?)?|ue)|tpice|tpiue)|" +
    "(" + persoJuge("CEDH") + "cour\\s+europ(?:eenne|[\\s.]*)\\s*(?:des\\s+)?(?:droits\\s+de\\s+l'\\s*homme|d[\\s.]*h)|cour\\s+eur\\.?\\s*(?:d[\\s.]*h|dr\\.?\\s*h)|cour\\s*e\\.?\\s?d\\.?\\s?h|c\\.?\\s?e\\.?\\s?d\\.?\\s?h)(?![a-z0-9])\\.?", "g");
  const PREFIXE_NUM = "(?:^|[^a-z0-9/])(?:(?:aff(?:aires?)?|req(?:uetes?)?)[\\s.]*(?:jointes\\s+|jtes\\s+)?)?(?:n[°ºo.]?s?\\s*)?";
  const RE_NUM_UE = new RegExp(PREFIXE_NUM + "(?:([ctf])\\s?[-\\s]\\s?(\\d{1,4})\\s?[/-]\\s?(\\d{2})|()(\\d{1,4})\\s?[/-]\\s?(\\d{2}))(?![\\d/-])");
  const RE_NUM_EDH = new RegExp(PREFIXE_NUM + "(\\d{2,5}\\s?/\\s?\\d{2})(?![\\d/-])");
  const RE_NUM_UE_SEUL = /(?:n[°ºo]s?\s*)?([ct])\s?-\s?(\d{1,4})\s?\/\s?(\d{2})(?![\d/])/g;
  const RE_NUM_EDH_SEUL = /(?:req(?:uete)?[\s.]*)?(?:n[°ºo]s?\s*)(\d{3,5}\s?\/\s?\d{2})(?![\d/])/g;
  const OPPOSES = /(?:^|[\s.])c(?:\.|\s?\/|ontre(?![a-z]))|\p{L}\s?\/\s?\p{L}/u;
  const MOTS_EUROPE = new Set([...MOTS_ENTRE, ..."aff affaire affaires jointes jtes gr gde grande gc plen point precite precitee precites notamment dite dit n e a i ii iii y van von der den of the and v".split(" ")]);
  // Ce qui sépare la juridiction, la date et le numéro : un nom de parties, pas une phrase.
  function nomEuropeen(brut) {
    const p = plier(brut).replace(/(?:^|[\s,])e\.?\s?a\.?(?=[\s,;)(]|$)/g, (x) => " ".repeat(x.length));
    if (/[;¤]|§/.test(p) || /^\s*\.\s+(?:le|la|les|l'|en|par|dans|une?|ce|cette)(?![a-z])/.test(p)) return false;
    if (/(?:^|[^a-z])(?:cass|crim|cjue|cjce|cedh|caa|conseil\s+d'\s*etat|loi|code|articles?|art|decret|directives?|conventions?|traites?|reglements?|cour|points?|ont|est|sont|etait|juge|dit|decide|que|qui|saisie?|rappele?|estime|considere|avait|enregistre)(?![a-z])/.test(p)) return false;
    if (/(?:^|\s)a\s/.test(p) && !/(?:^|\s)[AÀà]\s/.test(brut)) return false;
    if (OPPOSES.test(p)) return true;
    for (const m of p.matchAll(/[a-z0-9]+/g)) if (!/[\p{Lu}\d]/u.test(brut[m.index]) && !MOTS_EUROPE.has(m[0]) && !/[\p{L}'’-]/u.test(brut[m.index - 1] || " ")) return false;
    return true;
  }
  // « , arrêt du », « gr. ch., », « aff. » ne font pas partie du nom.
  function parties(brut) {
    const n = brut.replace(/\s+/g, " ").split(/[;§¤()\[\]«»"“”]|,?\s(?:points?|précité|aff\.|affaires?|n[°ºo]s?\s|req\.|préc\.|pt|cons\.|ECLI)/i).map((x) => x.replace(/^(?:[\s,.:–—-]|(?:arrêts?|du|rendue?s?|le|en date|dans|l['’]affaire|aff\.|affaire|gr\.?|gde|grande|ch\.?|chambre|plén\.?|\de?|sect\.?|section|dite?)(?=[\s,.]))+/i, "").replace(/(?:[\s,.:]|\s(?:du|le|rendue?|et))+$/, "")).find((x) => /\p{Lu}[\p{L}.'’]/u.test(x));
    return n ? n.slice(0, 120) : undefined;
  }

  // Minuscules sans accents, longueur inchangée : les positions restent celles du texte d'origine.
  function plier(t) {
    let r = "";
    for (let i = 0; i < t.length; i++) {
      const ch = t[i];
      if ("’‘ʼ`´".includes(ch)) r += "'";
      else if ("‐‑‒–—−".includes(ch)) r += "-";
      else if (ch === "º") r += "°";
      else if (ch === "à") r += ch; // « 1231 à 1231-7 » ne doit pas donner « A. 1231-7 »
      // À l'écran, l'accent de « à » est souvent lu de travers : « á », « â », « å », « À »…
      else if (/[À-Åá-åĀ-ąạảẠẢ]/.test(ch) && !/\p{L}/u.test(t[i - 1] || " ") && !/\p{L}/u.test(t[i + 1] || " ")) r += "à";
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
  // Lit les dix groupes de TEXTE et CONSTITUTION à partir du rang i ; g donne le texte d'origine, avec ses accents.
  function texteDuMatch(m, i) {
    if (m[i + 9]) return { nature: "constitution", date: "4 octobre 1958", code: "constitution", nomCode: "Constitution du 4 octobre 1958" };
    let nature, num, date;
    if (m[i + 8]) {
      const l = NOMMEES.find((x) => new RegExp("^(?:" + x[0] + ")$").test(m[i + 8]));
      [, nature, num, date] = l;
    } else {
      nature = m[i] || m[i + 3] ? "loi" : m[i + 1] ? "ordonnance" : "decret";
      num = m[i + 5] ? m[i + 5].replace(/\s/g, "") : "";
      date = m[i + 6] || m[i + 7] || "";
      if (!num && date) {
        const l = LOIS.find((x) => x[1] === nature && jourDe(x[3]) === jourDe(date));
        if (l) num = l[2];
      }
    }
    if (date) {
      const [j, mois, an] = jourDe(date).split("-");
      date = (j === "1" ? "1er" : j) + " " + ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"][mois - 1] + " " + an;
    }
    const t = { nature, code: nature + ":" + (num || date), nomCode: { loi: "loi", ordonnance: "ordonnance", decret: "décret" }[nature] + (num ? " n° " + num : "") + (date ? " du " + date : "") };
    if (num) t.numTexte = num;
    if (date) t.date = date;
    return t;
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

    // Vrai si b vient après a dans le même code : « 1833 à 1844 », mais ni « 1240 à 3 » ni « L. 110-1 à R. 110-2 ».
    function suit(a, b) {
      const lettres = (n) => /^[A-Z]*/.exec(n)[0], nombres = (n) => (n.match(/\d+/g) || []).map(Number);
      if (lettres(b) && lettres(a) !== lettres(b)) return false;
      const x = nombres(a), y = nombres(b);
      for (let i = 0; i < Math.max(x.length, y.length); i++) {
        const d = (y[i] === undefined ? -1 : y[i]) - (x[i] === undefined ? -1 : x[i]);
        if (d) return d > 0;
      }
      return b > a;
    }
    // ancre : fin de la mention entière (« article 637 code civil »), où poser la loupe.
    function ajouterArticles(debutListe, liste, code, base, finMention) {
      const premier = refs.length;
      const re = new RegExp("(" + NUM + ")(" + PRECISION + ")", "g");
      const finListe = debutListe + liste.length;
      let m;
      re.lastIndex = debutListe;
      while ((m = re.exec(t)) && m.index < finListe) {
        // « 1231 a 1231-7 » sans accent : le « a » minuscule est un mot, pas le préfixe « A. ».
        // De même « 1240 A 1244 », sans point ni virgule, si la suite des numéros s'y prête.
        const prec = refs.length > premier ? refs[refs.length - 1] : null;
        if (/^a\s/.test(m[1]) && (texte[m.index] === "a" || (prec && /^\d/.test(prec.numero) && /^\s+$/.test(t.slice(prec.fin, m.index)) && /^a\s+\d/.test(m[1]) && suit(prec.numero, normaliserNumero(m[1].slice(1)))))) { re.lastIndex = m.index + 1; continue; }
        const al = /al(?:inea)?s?[\s.]*(\d{1,2})|(\d{1,2})(?:er|e|eme)?\s+al/.exec(m[2]);
        const debut = m.index;
        const r = Object.assign({ type: "article", debut, fin: debut + m[0].length, numero: normaliserNumero(m[1]) }, base);
        // « CGI, art. 4 A », « LPF, art. L. 36 A » : ici le code est écrit avant, et seules les majuscules disent que la lettre fait partie du numéro.
        const lettre = code && !finMention && A_LETTRES.has(code.id) && m[0] === m[1] && /^\s(?!(?:DU|DE|ET|OU|AU|LA|LE|EN|IL|NE|SE|CE|UN|ON|SI)(?![A-Z]))[A-Z]{1,2}(?:-\d{1,2})?(?:\s(?:bis|ter|quater|quinquies|sexies|septies|octies|nonies|decies))?(?![\p{L}\d'’.])/u.exec(texte.slice(r.fin, r.fin + 20));
        if (lettre) { r.numero += lettre[0].replace(/\s/g, " "); r.fin += lettre[0].length; }
        if (code && code.nature) Object.assign(r, code);
        else if (code) {
          // « CPCE » désigne aussi le Code des postes, dont les articles s'arrêtent à deux chiffres (L. 34-5) ; ceux des procédures d'exécution en ont trois (L. 111-1).
          const k = code.id === "cpce" && /(?:^|[^a-z])c\.?\s?p\.?\s?c\.?\s?e(?![a-z])/.test(t.slice(Math.max(0, debutListe - 20), (finMention || finListe) + 1)) && /^[A-Z]?\*?\d{1,2}(?!\d)/.test(r.numero) ? CODES.find((x) => x.id === "postes") : code;
          r.code = k.id;
          r.nomCode = k.nom;
        }
        if (al) r.alinea = Number(al[1] || al[2]);
        if (/anc/.test(m[2])) r.ancien = true;
        if (/(^|[^a-z])s(uiv|[^a-z]|$)/.test(m[2])) r.etSuivants = true;
        const avant = refs.length > premier ? refs[refs.length - 1] : null;
        // « 1833 à 1844 » : une seule mention, qui va d'un article à l'autre.
        if (avant && !avant.jusqua && !avant.alinea && !avant.etSuivants && /^[\s¤]*[aà]'?[\s¤]*$/.test(t.slice(avant.fin, debut)) && suit(avant.numero, r.numero)) {
          const lettres = /^[A-Z]*\*?/.exec(avant.numero)[0];
          avant.jusqua = /^\d/.test(r.numero) ? lettres + r.numero : r.numero;
          avant.fin = avant.ancre = r.fin;
          avant.extrait = texte.slice(avant.debut, avant.fin);
          if (r.ancien) avant.ancien = true;
          continue;
        }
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

    // 0. Cours européennes : la juridiction, puis la date, le nom et le numéro, dans n'importe quel ordre.
    const EST_CONVENTION = "4-11-1950";
    function ajouterEurope(juridiction, debut, fin, date, pourvoi, nom) {
      const r = { type: "arret", juridiction, debut, fin, extrait: texte.slice(debut, fin) };
      if (/(?:^|[^a-z])(?:gr(?:ande)?|gde)[\s.]*ch|(?:^|[^a-z])gc(?![a-z])/.test(t.slice(debut, fin + 6))) r.formation = "Grande chambre";
      if (date) r.date = date.replace(/\s+/g, " ");
      if (pourvoi) r.pourvoi = pourvoi.replace(/\s/g, "").toUpperCase();
      if (nom) r.parties = nom;
      refs.push(r);
      occuper(debut, fin);
    }
    let e;
    RE_EUROPE.lastIndex = 0;
    while ((e = RE_EUROPE.exec(t))) {
      const ue = e[1] !== undefined, depart = e.index + e[0].length;
      if (lettreOuChiffre(t[e.index - 1]) || (!ue && RE_CONVENTION.test(t.slice(Math.max(0, e.index - 70), e.index)))) continue;
      // « … la CEDH. Le 3 mai 2018 » : le point termine une phrase.
      if (e[0].endsWith(".") && /^\s+(?:Le|La|Les|En|Par|Dans|Un|Une|Ce|Cette|Il|Elle)\s/.test(texte.slice(depart, depart + 10))) continue;
      const zone = t.slice(depart, depart + 260).split(/[;¤]/)[0], brut = texte.substr(depart, zone.length);
      const d = new RegExp(DATE).exec(zone), n = (ue ? RE_NUM_UE : RE_NUM_EDH).exec(zone);
      const place = (x) => x && { debut: x.index + (x === n && /^[^a-z0-9]/.test(x[0]) ? 1 : 0), fin: x.index + x[0].length };
      let date = null, num = null, fin = 0, nom;
      for (const x of d && n ? (d.index < n.index ? [d, n] : [n, d]) : [d || n]) {
        const p = place(x);
        if (!p || p.debut < fin || p.debut - fin > 150 || !nomEuropeen(brut.slice(fin, p.debut))) break;
        nom = nom || parties(brut.slice(fin, p.debut));
        x === d ? (date = d) : (num = n);
        fin = p.fin;
      }
      // La Convention est elle-même datée du 4 novembre 1950.
      if (!fin || (date && jourDe(date[0]) === EST_CONVENTION) || (!date && ue && !num[1] && num.index > 40)) continue;
      const bout = depart + fin;
      // « … la Cour de justice, l'arrêt rendu le 16 septembre 2014, entre les parties, par la cour d'appel ».
      if (!num && /^[\s,]*entre\s+les\s+(?:memes\s+)?parties/.test(t.slice(bout, bout + 30))) continue;
      if (!estLibre(e.index, bout)) continue;
      if (!nom && !num && /^[\s,(:«"“]*(?:aff\.\s*|affaire\s+)?\p{Lu}/u.test(brut.slice(fin))) nom = parties(brut.slice(fin, fin + 110).split(/\.\s+(?=\p{Lu}\p{Ll}{2})/u)[0]);
      // « n° 74374/14, Saumier c/ France » : le nom vient parfois après le numéro.
      if (!nom && num) {
        const x = /^[\s,(]*(\p{Lu}[^,;:§()\[\]\n]{1,60}?\s(?:c\.|c\s?\/|contre)\s*\p{Lu}[\p{L}'’-]+(?:[\s-]\p{Lu}[\p{L}'’-]+)?)/u.exec(brut.slice(fin));
        if (x) nom = x[1].replace(/\s+/g, " ");
      }
      const lettre = num && ue ? (num[1] || "").toUpperCase() : "";
      ajouterEurope(!ue ? "CEDH" : /^[TF]$/.test(lettre) || (!lettre && /^t/.test(e[1])) ? "TUE" : "CJUE", e.index, bout, date && brut.substr(date.index, date[0].length),
        num && (ue ? (lettre ? lettre + "-" + num[2] + "/" + num[3] : num[5] + "/" + num[6]) : num[1]), nom);
      RE_EUROPE.lastIndex = bout;
    }
    // « arrêt du 5 octobre 2004, Pfeiffer e.a. (C-397/01) », « Couderc c. France, n° 40454/07 » : le numéro suffit, la date est à côté.
    function numeroSeul(m, juridiction, pourvoi) {
      let debut = m.index, fin = debut + m[0].length, date, nom;
      const recul = Math.max(0, debut - 170), avant = t.slice(recul, debut), dates = Array.from(avant.matchAll(new RegExp(DATE, "g"))), d = dates[dates.length - 1];
      const entre = d && texte.slice(recul + d.index + d[0].length, debut).replace(/[(\[]\s*$/, "");
      if (d && nomEuropeen(entre) && !/\d\s?\/\s?\d/.test(entre) && estLibre(recul + d.index, debut)) {
        date = texte.substr(recul + d.index, d[0].length);
        nom = parties(entre);
        debut = recul + d.index;
      } else {
        const x = new RegExp("^[\\s,()]*(?:du\\s+)?(" + DATE + ")").exec(t.slice(fin, fin + 45));
        if (x && estLibre(fin, fin + x[0].length)) { date = texte.substr(fin + x[0].length - x[1].length, x[1].length); fin += x[0].length; }
      }
      ajouterEurope(juridiction, debut, fin, date, pourvoi, nom);
    }
    parcourir(RE_NUM_UE_SEUL, (m) => {
      if (!/[CT]/.test(texte[m.index + m[0].indexOf(m[1] , /^n/.test(m[0]) ? 1 : 0)])) return false;
      numeroSeul(m, m[1] === "t" ? "TUE" : "CJUE", m[1] + "-" + m[2] + "/" + m[3]);
    });
    parcourir(RE_NUM_EDH_SEUL, (m) => {
      if (!/(?:^|\s)c(?:\.|\s?\/|ontre)\s*(?:la\s+|le\s+|l'\s*|les\s+)?[a-z][a-z\s'-]{2,25}(?:\s*[(\[]\s*(?:gc|gr\.?\s*ch\.?)\s*[)\]])?[\s,(]*(?:\d{1,2}(?:er)?\s+[a-z]+\.?\s+\d{4}[\s,(]*)?$/.test(t.slice(Math.max(0, m.index - 80), m.index))) return false;
      numeroSeul(m, "CEDH", m[1]);
    });

    // 0 bis. Juges administratif et constitutionnel.
    let j;
    RE_JUGE.lastIndex = 0;
    while ((j = RE_JUGE.exec(t))) {
      const rang = [1, 2, 3, 4].find((i) => j[i]), sigle = j[rang].replace(/[\s.]/g, "").length <= 3, juge = JUGES[rang - 1];
      // Une abréviation de l'utilisateur doit être écrite comme il l'a donnée, majuscules comprises.
      const lue = compact(texte.substr(j.index, j[rang].length)), perso = PERSO.juges.some((p) => p.juge === juge && compact(p.abr) === lue);
      if (lettreOuChiffre(t[j.index - 1]) || (sigle && !perso && !/^[\p{Lu}\s.]+$/u.test(texte.substr(j.index, j[rang].length)))) continue;
      const depart = j.index + j[0].length, zone = t.slice(depart, depart + 150);
      if (sigle && /\d\s?\/\s?$/.test(t.slice(Math.max(0, j.index - 4), j.index))) continue; // « directive 2001/83/CE du 6 novembre 2001 »
      if (/(?:reglement|directive|decision|traite|marquage|norme)s?\s*\(?\s*$/.test(t.slice(Math.max(0, j.index - 14), j.index)) && sigle) continue;
      // « … le Conseil d'État. Le 3 mai 2018 » : le point termine une phrase.
      if (!sigle && /^(?:conseil|tribunal|cour)/.test(j[rang]) && j[0].endsWith(".")) continue;
      const d = new RegExp(DATE).exec(zone), n = new RegExp("(?:^|[^a-z0-9])" + NUM_JUGE[juge]).exec(zone);
      const ici = (x, de) => x && entreDeux(texte.slice(depart + de, depart + x.index), de > 0 && x === n && /n\s*[°ºo]/.test(x[0]));
      const bornes = (x) => [x.index, x.index + x[0].length];
      let date = null, num = null, fin = 0;
      const [premier, second] = d && n ? (d.index < n.index ? [d, n] : [n, d]) : [d || n, null];
      if (ici(premier, 0) && premier.index < 90) {
        premier === d ? (date = d) : (num = n);
        fin = bornes(premier)[1];
        if (second && second.index >= fin && second.index - fin < 90 && ici(second, fin)) {
          second === d ? (date = d) : (num = n);
          fin = bornes(second)[1];
        }
      }
      // « CC » désigne aussi le Code civil : il faut alors un numéro DC ou QPC.
      if (!fin || (juge === "CC" && sigle && !perso && !num)) continue;
      const debut = j.index, bout = depart + fin;
      if (!estLibre(debut, bout)) continue;
      const milieu = zone.slice(0, fin), r = { type: "arret", juridiction: juge, debut, fin: bout, extrait: texte.slice(debut, bout) };
      if (/(?:^|[^a-z])ass(?:emblee)?(?![a-z])/.test(milieu)) r.formation = "Assemblée";
      else if (/(?:^|[^a-z])sect(?:ion)?(?![a-z])/.test(milieu) && !/sous/.test(milieu)) r.formation = "Section";
      const v = juge === "CAA" && VILLE.exec(milieu);
      if (v) r.ville = v[1][0].toUpperCase() + v[1].slice(1);
      if (date) r.date = texte.substr(depart + date.index, date[0].length).replace(/\s+/g, " ");
      if (num) r.pourvoi = num[1].replace(/[\s.]/g, "").toUpperCase() + (juge === "CC" ? " " + num[2].toUpperCase() : "");
      refs.push(r);
      occuper(debut, bout);
      RE_JUGE.lastIndex = bout;
    }
    // « n° 71-44 DC », « 2010-1 QPC du 28 mai 2010 » : la nature suffit à reconnaître le Conseil constitutionnel.
    parcourir(new RegExp("(?:decisions?\\s+)?(?:n[°ºo.]?s?\\s*)?" + NUM_CC + "(?:[\\s,(]*(?:du\\s+)?(" + DATE + "))?", "g"), (m) => {
      const fin = m.index + m[0].length, nature = texte.slice(m.index).match(/\d\s*(DC|QPC|LP|RIP)(?![A-Za-z])/);
      if (!nature || plier(nature[1]) !== m[2]) return false;
      const r = { type: "arret", juridiction: "CC", debut: m.index, fin, extrait: texte.slice(m.index, fin), pourvoi: m[1].replace(/\s/g, "") + " " + m[2].toUpperCase() };
      if (m[3]) r.date = texte.substr(m.index + m[0].lastIndexOf(m[3]), m[3].length).replace(/\s+/g, " ");
      refs.push(r);
      occuper(m.index, fin);
    });

    // Une abréviation très courte (« C1 », « AP ») doit être écrite comme l'utilisateur l'a donnée, majuscules comprises.
    const malEcrite = (m, lue) => {
      const p = chambrePerso(lue);
      return !!p && compact(p.abr).length <= 3 && !compact(texte.substr(m.index + m[0].indexOf(lue), lue.length)).startsWith(compact(p.abr));
    };
    // 1. Arrêts d'abord, pour que « Civ. 1re » ne soit jamais pris pour le Code civil.
    parcourir(RE_ARRET, (m) => {
      if (malEcrite(m, m[1] || m[2])) return false;
      const fin = m.index + m[0].length;
      const r = { type: "arret", debut: m.index, fin, extrait: texte.slice(m.index, fin), formation: nomFormation(m[1] || m[2]), date: texte.substr(m.index + m[0].indexOf(m[3]), m[3].length).replace(/\s+/g, " ") };
      // « 3e cass. », « 1re Cass. civ. » : le rang est écrit avant.
      const rang = !m[2] && (!r.formation || r.formation === "Chambre civile") && RE_RANG_AVANT.exec(t.slice(Math.max(0, m.index - 20), m.index));
      if (rang) { r.formation = nomFormation(rang[1] + " civ"); r.debut -= rang[0].length - rang[0].indexOf(rang[1]); r.extrait = texte.slice(r.debut, fin); }
      if (m[4]) r.pourvoi = normaliserPourvoi(m[4]);
      refs.push(r); occuper(m.index, fin);
    });
    parcourir(RE_ARRET_NOMME, (m) => {
      if (malEcrite(m, m[3] || m[4])) return false;
      const fin = m.index + m[0].length, rang = m[2], milieu = m[5];
      const nom = texte.substr(m.index + m[1].length, milieu.length).replace(/^[\s.,;:(«"'“”]+/, "");
      // Un nom commence par une majuscule ; « Cass. a jugé le 3 mai 2018 » n'est pas une référence.
      if (nom ? !/^\p{Lu}/u.test(nom) || AUTRE_JUGE.test(milieu) || RE_VERBE.test(milieu) : !rang) return false;
      // Chambre seule, sans « Cass. » : une majuscule est exigée, et pas de cour d'appel juste avant.
      if (m[4] && (!/[\p{Lu}\d]/u.test(texte[m.index]) || AUTRE_JUGE.test(t.slice(Math.max(0, m.index - 45), m.index)))) return false;
      const r = { type: "arret", debut: m.index, fin, extrait: texte.slice(m.index, fin), formation: rang ? nomFormation(rang + " civ") : nomFormation(m[3] || m[4]),
        date: texte.substr(m.index + m[0].lastIndexOf(m[6]), m[6].length).replace(/\s+/g, " ") };
      if (m[7]) r.pourvoi = normaliserPourvoi(m[7]);
      if (!r.formation) delete r.formation;
      refs.push(r);
      occuper(m.index, fin);
    });
    parcourir(RE_POURVOI, (m) => {
      const fin = m.index + m[0].length;
      refs.push({ type: "arret", debut: m.index, fin, extrait: texte.slice(m.index, fin), pourvoi: normaliserPourvoi(m[1]) });
      occuper(m.index, fin);
    });

    // Le nom d'un grand arrêt écrit à côté de sa date suffit à donner son numéro.
    for (const r of refs) {
      if (r.type !== "arret" || r.pourvoi || !r.date) continue;
      const autour = t.slice(Math.max(0, r.debut - 40), r.fin + 40);
      const connu = NOMS.find((x) => x[3] && jourDe(x[3]) === jourDe(r.date) && new RegExp("(?:^|[^a-z])(?:" + x[0] + ")(?![a-z])").test(autour));
      if (connu && connu[5] === r.juridiction) { r.nom = connu[1]; if (connu[4]) r.pourvoi = connu[4]; }
    }

    // Grands arrêts cités par leur nom ; si la référence est écrite à côté, elle suffit.
    parcourir(RE_NOMS, (m) => {
      const depart = m.index + m[0].length - m[1].length, re = new RegExp(UN_NOM, "g");
      let n;
      while ((n = re.exec(m[1]))) {
        const debut = depart + n.index, fin = debut + n[0].length;
        const [, nom, formation, date, pourvoi, juridiction] = NOMS.find((x) => new RegExp("^(?:" + x[0] + ")$").test(n[0]));
        const voisine = refs.find((r) => r.type === "arret" && r.debut < fin + 60 && r.fin > debut - 60 && r.juridiction === juridiction && ((pourvoi && r.pourvoi === pourvoi) || (r.date && date && jourDe(r.date) === jourDe(date))));
        if (voisine) { voisine.nom = nom; voisine.pourvoi = voisine.pourvoi || pourvoi; continue; }
        refs.push({ type: "arret", debut, fin, extrait: texte.slice(debut, fin), nom, formation, date, pourvoi, juridiction });
        occuper(debut, fin);
      }
    });
    // Date sans chambre : seulement après le mot « arrêt », et s'il ne s'agit pas d'une autre juridiction.
    parcourir(RE_ARRET_DATE, (m) => {
      const fin = m.index + m[0].length, qui = quiARendu(t, m.index, fin, m[1]);
      if (qui ? qui.juge === "autre" : AUTRE_JUGE.test(m[1]) || AUTRE_JUGE.test(t.slice(Math.max(0, m.index - 45), m.index))) return false;
      const date = texte.substr(m.index + m[0].lastIndexOf(m[2]), m[2].length).replace(/\s+/g, " ");
      // Un numéro de pourvoi juste après la date règle la question ; il a déjà sa mention, qui gagne la date.
      const deja = refs.find((r) => r.type === "arret" && r.pourvoi && r.debut >= fin && /^\s*,?\s*\(?$/.test(t.slice(fin, r.debut)));
      if (deja) {
        deja.date = deja.date || date;
        deja.debut = m.index;
        deja.extrait = texte.slice(m.index, deja.fin);
        occuper(m.index, fin);
        return;
      }
      refs.push({ type: "arret", debut: m.index, fin, extrait: texte.slice(m.index, fin), date,
        juridiction: qui && qui.juge !== "CASS" ? qui.juge : undefined, formation: qui ? qui.formation : undefined, jugeInconnu: !qui || undefined });
      occuper(m.index, fin);
    });

    for (const re of [RE_PERSO_PREAMBULE, RE_PREAMBULE]) if (re) parcourir(re, (m) => {
      const fin = m.index + m[0].length, lu = m[1] || m[2] || m[3] || m[4], numero = lu === "premier" ? "1" : lu;
      if (Number(numero) < 1 || Number(numero) > 18) return false;
      refs.push({ type: "article", debut: m.index, fin, ancre: fin, extrait: texte.slice(m.index, fin), numero: String(Number(numero)), nature: "traite", code: "traite:preambule46", nomCode: "Préambule de la Constitution du 27 octobre 1946" });
      occuper(m.index, fin);
    });
    parcourir(RE_PREAMBULE_ENTIER, (m) => {
      const fin = m.index + m[0].replace(/\.$/, "").length;
      refs.push({ type: "article", debut: m.index, fin, ancre: fin, extrait: texte.slice(m.index, fin), numero: "1", jusqua: "18", nature: "traite", code: "traite:preambule46", nomCode: "Préambule de la Constitution du 27 octobre 1946" });
      occuper(m.index, fin);
    });
    parcourir(RE_TRAITE_INV, (m) => {
      const fin = m.index + m[0].length, liste = m[TRAITES.length + 1], suite = t.slice(fin, fin + 220);
      if (RE_CODE_ICI.test(suite) || RE_TEXTE_ICI.test(suite) || RE_TRAITE_ICI.test(suite) || RE_ACTE_ICI.test(suite) || RE_HORS_ICI.test(suite) || (RE_PERSO_ICI && RE_PERSO_ICI.test(suite))) return false;
      if (new RegExp(ART + LISTE + LIEN + "$").test(t.slice(Math.max(0, m.index - 60), m.index))) return false;
      ajouterArticles(fin - liste.length, liste, traiteDuMatch(m), {});
      occuper(m.index, fin);
    });
    parcourir(RE_ACTE_INV, (m) => {
      const fin = m.index + m[0].length, liste = m[NB_ACTE + 1], suite = t.slice(fin, fin + 220), lu = acteDuMatch(m, 1);
      if (!lu || RE_CODE_ICI.test(suite) || RE_TEXTE_ICI.test(suite) || RE_TRAITE_ICI.test(suite) || RE_ACTE_ICI.test(suite) || RE_HORS_ICI.test(suite)) return false;
      if (lettreOuChiffre(t[m.index - 1]) || new RegExp(ART + LISTE + LIEN + "$").test(t.slice(Math.max(0, m.index - 60), m.index))) return false;
      ajouterArticles(fin - liste.length, liste, lu, {});
      occuper(m.index, fin);
    });
    if (RE_PERSO_INV) parcourir(RE_PERSO_INV, (m) => {
      const fin = m.index + m[0].length, liste = m[PERSO.textes.length + 1], suite = t.slice(fin, fin + 160);
      if (RE_CODE_ICI.test(suite) || RE_TEXTE_ICI.test(suite) || RE_HORS_ICI.test(suite) || RE_PERSO_ICI.test(suite)) return false;
      if (new RegExp(ART + LISTE + LIEN + "$").test(t.slice(Math.max(0, m.index - 60), m.index))) return false;
      ajouterArticles(fin - liste.length, liste, PERSO.textes.find((_, i) => m[i + 1] !== undefined).texte, {});
      occuper(m.index, fin);
    });
    // « Loi n° 89-462 du 6 juillet 1989, art. 15 », sauf si un autre texte suit l'article : « la loi du 5 juillet 1985, art. 1240 C. civ. ».
    parcourir(RE_TEXTE_INV, (m) => {
      const fin = m.index + m[0].length, liste = m[11], suite = t.slice(fin, fin + 160);
      if (RE_CODE_ICI.test(suite) || RE_TEXTE_ICI.test(suite) || RE_HORS_ICI.test(suite)) return false;
      // « article 37 de la loi n° 91-647, article 38 du même texte » : la loi appartient au premier article.
      if (new RegExp(ART + LISTE + LIEN + "$").test(t.slice(Math.max(0, m.index - 60), m.index))) return false;
      ajouterArticles(fin - liste.length, liste, texteDuMatch(m, 1), {});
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
      const p = RE_PERSO_ICI && RE_PERSO_ICI.exec(suite);
      const k = !p && RE_CODE_ICI.exec(suite);
      // La Constitution de 1946 ne doit pas être prise pour celle de 1958.
      let tr = !p && !k && RE_TRAITE_ICI.exec(t.slice(fin, fin + 220)), lu = tr && traiteDuMatch(tr);
      if (!p && !k && !tr && (tr = RE_ACTE_ICI.exec(t.slice(fin, fin + 220))) && !(lu = acteDuMatch(tr, 1))) tr = null;
      const loi = !k && !tr && RE_TEXTE_ICI.exec(t.slice(fin, fin + 160));
      if (p && estLibre(fin, fin + p[0].length)) {
        ajouterArticles(debutListe, m[1], PERSO.textes.find((_, i) => p[i + 1] !== undefined).texte, base, fin + p[0].length);
        occuper(m.index, fin + p[0].length);
      } else if (k && estLibre(fin, fin + k[0].length)) {
        if (/(^|[^a-z])anc(ien)?(?![a-z])/.test(k[0].slice(0, 25))) base.ancien = true;
        ajouterArticles(debutListe, m[1], codeDuMatch(k, 1), base, fin + k[0].length);
        occuper(m.index, fin + k[0].length);
      } else if (loi && estLibre(fin, fin + loi[0].length)) {
        ajouterArticles(debutListe, m[1], texteDuMatch(loi, 1), base, fin + loi[0].length);
        occuper(m.index, fin + loi[0].length);
      } else if (tr && estLibre(fin, fin + tr[0].length)) {
        ajouterArticles(debutListe, m[1], lu, base, fin + tr[0].length);
        occuper(m.index, fin + tr[0].length);
      } else if (h) {
        occuper(m.index, fin + h[0].length);
      } else {
        // Un code qu'Oculuris ne connaît pas, ou mal lu : surtout pas le code par défaut.
        sansCode.push([m.index, fin, debutListe, m[1], base, RE_CODE_INCONNU.test(suite)]);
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
    for (const [a, b, d, liste, base, inconnu] of sansCode) {
      if (!estLibre(a, b)) continue;
      ajouterArticles(d, liste, inconnu ? null : defaut, Object.assign({ codeSuppose: true }, base));
      occuper(a, b);
    }
    for (const r of refs) if (!r.ancre) r.ancre = r.fin;
    return refs.sort((x, y) => x.debut - y.debut);
  }

  // « 17 nov. 2000 » et « 17/11/2000 » donnent la même clé.
  function jourDe(s) {
    const p = plier(s).split(/[\s/.]+/).filter(Boolean);
    const m = /^\d+$/.test(p[1]) ? Number(p[1]) : MOIS.findIndex((x) => new RegExp("^" + x + "$").test(p[1])) + 1;
    return parseInt(p[0], 10) + "-" + m + "-" + p[2];
  }
  function normaliserPourvoi(s) {
    const d = s.replace(/\D/g, "");
    return d.slice(0, 2) + "-" + d.slice(2, 4) + "." + d.slice(4);
  }
  function chambrePerso(s) {
    return s && PERSO.chambres.find((p) => new RegExp("^" + p.motif + "[\\s.,;(]*(?:du\\s+)?$").test(s));
  }
  // « Cour de cassation, 1re chambre civile », « Cass. soc. », « Assemblée plénière » : une chambre et rien d'autre.
  function chambreSeule(s) {
    const m = new RegExp("^(?:" + COUR + ")?(" + FORMATION + ")[\\s.]*$").exec(s);
    return m ? nomFormation(m[1]) : null;
  }
  function nomFormation(s) {
    if (!s) return undefined;
    const perso = chambrePerso(s);
    if (perso) return perso.formation;
    const n = /[123]/.exec(s.replace("premiere", "1").replace("deuxieme", "2").replace("troisieme", "3"));
    if (/plen/.test(s)) return "Assemblée plénière";
    if (/reun/.test(s)) return "Chambres réunies";
    if (/mixte/.test(s)) return "Chambre mixte";
    if (/civ/.test(s)) return n ? ["1re", "2e", "3e"][n[0] - 1] + " chambre civile" : "Chambre civile";
    if (/com/.test(s)) return "Chambre commerciale";
    if (/soc/.test(s)) return "Chambre sociale";
    if (/crim/.test(s)) return "Chambre criminelle";
    return "Chambre des requêtes";
  }

  return { detecter, plier, chambreSeule, CODES: BASE.map(({ id, nom }) => ({ id, nom })), ACTES: ACTES.map(([celex]) => { const a = acteConnu(celex); return { id: a.code, nom: a.nomCode }; }) };
  }

  const vide = { codes: [], textes: [], noms: [], juges: [], preambules: [], chambres: [] };
  const base = creer(vide);
  let courant = base;

  const JURIDICTIONS = { "conseil d'etat": "CE", "tribunal des conflits": "TC", "cour administrative d'appel": "CAA", "conseil constitutionnel": "CC", "cour de cassation": "CASS", "cour de justice de l'union europeenne": "CJUE", "cour europeenne des droits de l'homme": "CEDH" };
  const NOMS_JURIDICTIONS = { CE: "Conseil d'État", TC: "Tribunal des conflits", CAA: "Cour administrative d'appel", CC: "Conseil constitutionnel", CASS: "Cour de cassation", CJUE: "Cour de justice de l'Union européenne", CEDH: "Cour européenne des droits de l'homme" };

  // Ce que désigne une référence écrite normalement : « Code de la consommation », « loi n° 85-677 », « Civ. 1re, 3 mai 2000, n° 98-11.381 ».
  function comprendre(cible) {
    const juge = JURIDICTIONS[base.plier(cible).trim().replace(/\s+/g, " ")];
    if (juge) return { genre: "juge", juge, libelle: NOMS_JURIDICTIONS[juge] };
    const pli = base.plier(cible).trim().replace(/\s+/g, " ").replace(/^(?:le |la |les |l')\s*/, "");
    if (/^preambule(?: (?:de (?:la )?constitution )?(?:du 27 octobre |de )?(?:19)?46)?$/.test(pli)) return { genre: "preambule", libelle: "Préambule de la Constitution du 27 octobre 1946" };
    const formation = base.chambreSeule(pli), chambre = formation && { genre: "chambre", formation, libelle: NOMS_JURIDICTIONS.CASS + ", " + formation };
    // « com. » et « civ. » seuls désignent plutôt un code.
    if (chambre && !/^[a-z]+[. ]*$/.test(pli)) return chambre;
    const a = base.detecter("art. 1 " + cible, {}).find((r) => r.type === "article" && r.code);
    if (a && a.nature) return { genre: "texte", libelle: a.nomCode, texte: { nature: a.nature, code: a.code, nomCode: a.nomCode, numTexte: a.numTexte, date: a.date } };
    if (a) return { genre: "code", id: a.code, libelle: a.nomCode };
    if (chambre) return chambre;
    // Un texte daté mais inconnu (« Convention de Vienne du 11 avril 1980 ») n'est pas un arrêt nommé.
    if (/^(?:code|conventions?|traite|protocole|charte|declaration|preambule|constitution|loi|ordonnance|decret|arretes?(?= )(?! \d)|circulaire|instruction|directive|reglement|decision|recommandation|statuts?|accord|avenant|contrat|avis|rapport|pacte|bulletin)(?![a-z])/.test(pli) && !/^arrets? /.test(pli)) {
      const seul = base.detecter(cible, {}).find((x) => x.type === "arret");
      return seul ? { genre: "arret", ref: seul, libelle: [NOMS_JURIDICTIONS[seul.juridiction || "CASS"], seul.formation, seul.date, seul.pourvoi && "n° " + seul.pourvoi].filter(Boolean).join(", ") } : null;
    }
    const r = base.detecter(cible, {}).concat(base.detecter("arrêt " + cible, {})).find((x) => x.type === "arret");
    if (!r) return null;
    return { genre: "arret", ref: r, libelle: [NOMS_JURIDICTIONS[r.juridiction || "CASS"], r.formation, r.date, r.pourvoi && "n° " + r.pourvoi].filter(Boolean).join(", ") };
  }

  // Une abréviation telle que l'utilisateur l'écrit devient un motif tolérant : points, espaces, et « ° » souvent mal lu à l'écran.
  function motif(abr) {
    const p = base.plier(abr).trim().replace(/^[.\s]+|[.\s]+$/g, "");
    if (!/[a-z]/.test(p) || p.replace(/[\s.]/g, "").length < 2) return null;
    return p.replace(/[\s.]+|[°º]|[^a-z0-9]/g, (x) => (/^[\s.]/.test(x) ? "[\\s.]*" : /[°º]/.test(x) ? "[°ºo0]" : x === "'" ? "'\\s*" : "\\" + x));
  }

  // liste : [{ abr: "C°", cible: "Constitution" }]. Renvoie pour chacune ce qui a été compris, ou l'erreur.
  function configurer(liste) {
    const perso = { codes: [], textes: [], noms: [], juges: [], preambules: [], chambres: [] };
    const verdicts = (liste || []).map(({ abr, cible }) => {
      const c = comprendre(cible || "");
      if (!c) return { ok: false, message: "Référence non comprise" };
      const court = c.genre === "arret" ? abr.replace(/^\s*(?:arr[êe]ts?|jurisprudences?|affaires?)\s+/i, "") : abr;
      const m = motif(court);
      if (!m) return { ok: false, message: "Abréviation trop courte" };
      if (c.genre === "code") perso.codes.push({ id: c.id, motif: m });
      else if (c.genre === "texte") perso.textes.push({ motif: m, texte: c.texte });
      else if (c.genre === "preambule") perso.preambules.push(m);
      // « 1CIV » se lit aussi « 1 CIV ».
      else if (c.genre === "chambre") perso.chambres.push({ formation: c.formation, motif: m.replace(/^([123])(?=[a-z])/, "$1[\\s.]*"), abr: court });
      else if (c.genre === "juge") perso.juges.push({ juge: c.juge, motif: m, abr: court });
      else perso.noms.push([m, court.trim(), c.ref.formation, c.ref.date, c.ref.pourvoi, c.ref.juridiction]);
      const avant = c.genre === "code" || c.genre === "texte" ? base.detecter("art. 1 " + abr, {}).find((r) => r.code) : null;
      return { ok: true, message: c.libelle + (avant && avant.nomCode !== c.libelle ? " (désignait jusqu'ici : " + avant.nomCode + ")" : "") };
    });
    courant = creer(perso);
    return verdicts;
  }

  const api = { detecter: (t, o) => courant.detecter(t, o), configurer, CODES: base.CODES, ACTES: base.ACTES };
  if (typeof module !== "undefined" && module.exports) module.exports = api;
  else root.DetecteurJuridique = api;
})(typeof globalThis !== "undefined" ? globalThis : this);
