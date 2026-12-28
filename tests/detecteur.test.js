const { detecter } = require("../detecteur.js");
const f = (r) => r.type === "arret"
  ? (r.juridiction || "ARRET") + " " + [r.formation, r.ville, r.date, r.pourvoi].filter(Boolean).join("|")
  : (r.code || "?") + " " + r.numero + (r.jusqua ? "→" + r.jusqua : "") + (r.alinea ? " al" + r.alinea : "") + (r.ancien ? " anc" : "") + (r.etSuivants ? " s" : "") + (r.codeSuppose ? " ?" : "");
const cas = [
  ["art. L. 211-4 CIBS", "cibs L211-4"], ["L211-4 cibs", "cibs L211-4"], ["article L. 312-1 du code des impositions sur les biens et services", "cibs L312-1"],
  ["CIBS, art. L. 211-139 et L. 211-140", "cibs L211-139, cibs L211-140"], ["art. L. 421-70 C. imp. b. et serv.", "cibs L421-70"],
  ["art. 256 du code général des impôts et art. L. 211-4 du code des impositions sur les biens et services", "cgi 256, cibs L211-4"],
  ["article 256 du code général des impôts", "cgi 256"], ["article 39 A du code général des impôts", "cgi 39 A"],
  // Deux codes pour un même sigle, et numéros propres aux textes fiscaux
  ["art. L. 34-5 CPCE", "postes L34-5"], ["art. L. 111-1 CPCE", "cpce L111-1"], ["art. L. 34-5 du code des postes et des communications électroniques", "postes L34-5"], ["CPCE, art. R. 20-1", "postes R20-1"],
  ["art. 199 undecies B du CGI", "cgi 199 undecies B"], ["art. 1609 nonies C CGI", "cgi 1609 nonies C"], ["art. 235 ter ZD du CGI", "cgi 235 ter ZD"], ["art. 44 du CGI et art. 5 de la loi", "cgi 44"], ["art. 414 du code des douanes", "douanes 414"], ["414 C. douanes", "douanes 414"],
  ["art. 47 CDFUE", "traite:charte 47"], ["art. 47 ChDFUE", "traite:charte 47"], ["art. 8 CESDH", "traite:convedh 8"], ["art. 17 GDPR", "ue:32016R0679 17"],
  ["CGI, art. 4 A", "cgi 4 A"], ["CGI, art. 150-0 F", "cgi 150-0 F"], ["LPF, art. L. 36 A", "lpf L36 A"], ["CSS, art. L. 172-1 A", "css L172-1 A"], ["art. L. 172-1 A CSS", "css L172-1 A"], ["C. douanes, art. 67 ter A", "douanes 67 ter A"], ["CGI, art. 4 Le texte", "cgi 4"], ["CGI, art. 4 A. Dupont", "cgi 4"], ["VU LES ARTICLES L 241 ET L 242 DU CODE DE LA SECURITE SOCIALE", "css L241, css L242"], ["DE L'ARTICLE 430 DU CODE DES DOUANES", "douanes 430"], ["CGI, ART. 209 DU TEXTE", "cgi 209"],
  ["CGI ann. II, art. 371 AS", "? 371 ?"], ["C. com. loc., art. 142", "? 142 ?"], ["art. 142 C. com. loc.", "? 142 ?"], ["art. L. 011-1 C. trav. Mayotte", "? L011-1 ?"], ["art. 8 C. trav. mar.", "travmar 8"], ["art. 5 C. civ. Marie", "civ 5"], ["C. pens. retr. marins, art. L. 38", "marins L38"],
  // Pièges : ni le Code civil, ni un autre code
  ["art. 3-1 CIDE", ""], ["art. 14 PIDCP", ""], ["art. 5 de l'arrêté du 3 mai 2018", ""], ["art. 12 du code de déontologie des architectes", "archi 12"], ["art. 80 du code des marchés publics", "? 80 ?"], ["des articles L. 1226-9 et L. 1226-13 du code du travail. 2° ALORS QUE", "trav L1226-9, trav L1226-13"], ["art. 50 de l'annexe III au CGI", ""], ["article 5 du CCAG", ""], ["art. 7 de la CVIM", ""],
  ["article 1240 du code", "? 1240 ?"], ["article 1240, notre analyse", "? 1240 ?"], ["la loi, notre bien commun, art. 5 C. civ.", "civ 5"], ["art. 5 du code du travail", "trav 5"], ["C. de la Tour, 3 rue", ""], ["12 c. de cuisine", ""], ["3 min", ""], ["l'art de la route 66", ""], ["en 2016 cdt Martin", ""],
  ["6 C. min. dehors", ""], ["12 for ever", ""], ["art. 2 min", "? 2 ?"], ["loi du 17 août 2015, art. 3", "loi:17 août 2015 3"], ["lilas, art. 6", "? 6 ?"], ["C.C. 12", ""],
  ["(article 637 code civil)", "civ 637"], ["art. 637 cciv", "civ 637"], ["645 cciv.", "civ 645"], ["645 civ.", "civ 645"],
  ["645 C. civ.", "civ 645"], ["645 c.civ", "civ 645"], ["645 CC", "civ 645"], ["art 1240 du Code civil", "civ 1240"],
  ["l’article 1240 du code civil", "civ 1240"], ["art.1240 civ", "civ 1240"], ["ART. 1240 C.CIV.", "civ 1240"],
  ["L111-1 cpi", "cpi L111-1"], ["art. L. 111-1 CPI", "cpi L111-1"], ["art L 111-1 c. propr. intell.", "cpi L111-1"],
  ["L. 225-38 ccom", "com L225-38"], ["art. L. 225-38 C. com.", "com L225-38"], ["L225-38 com.", "com L225-38"],
  ["art. L. 1231-1 C. trav.", "trav L1231-1"], ["L. 1231-1 ctrav", "trav L1231-1"], ["R. 1234-2 du code du travail", "trav R1234-2"],
  ["art. 700 CPC", "cpc 700"], ["700 cpc", "cpc 700"], ["art. 9 C. pr. civ.", "cpc 9"], ["article 1032 du code de procédure civile", "cpc 1032"],
  ["art. 121-3 C. pén.", "cp 121-3"], ["121-3 cp", "cp 121-3"], ["art. L. 121-12 C. assur.", "assur L121-12"], ["L. 121-12 c. ass.", "assur L121-12"],
  ["art. L. 212-1 C. conso.", "conso L212-1"], ["L212-1 cconso", "conso L212-1"], ["art. L. 2111-1 CSP", "csp L2111-1"],
  ["art. 1240 et 1241 C. civ.", "civ 1240, civ 1241"], ["articles 1103, 1104 et 1193 du code civil", "civ 1103, civ 1104, civ 1193"],
  ["art. 1231 à 1231-7 cciv", "civ 1231→1231-7"], ["art. 1240 s. C. civ.", "civ 1240 s"], ["art. 1103 et s. C. civ.", "civ 1103 s"],
  ["art. 1242, al. 1er, C. civ.", "civ 1242 al1"], ["1242 al. 1 cciv", "civ 1242 al1"], ["C. civ., art. 1240", "civ 1240"], ["Ccom L. 223-22", "com L223-22"],
  ["art. 1382 anc. C. civ.", "civ 1382 anc"], ["ancien article 1382 du code civil", "civ 1382 anc"], ["art. 1382 de l'ancien code civil", "civ 1382 anc"],
  ["art. 150-0 B ter du CGI", "cgi 150-0 B ter"], ["art. 39 A CGI", "cgi 39 A"], ["article 1er du code civil", "civ 1"],
  ["l'article 1346 prévoit", "? 1346 ?"], ["art. 1346-1 et le débiteur", "? 1346-1 ?"], ["art. 1240 C. civ. et art. 700 CPC", "civ 1240, cpc 700"],
  ["(645 cciv, 646 cciv)", "civ 645, civ 646"], ["art. 1240\nC. civ.", "civ 1240"],
  ["art. 1231 a 1231-7 cciv", "civ 1231→1231-7"], ["art. A. 444-32 C. com.", "com A444-32"], ["637 c civ", "civ 637"], ["645 CCIV", "civ 645"], ["645 code civ.", "civ 645"], ["art L113-2 cass", "? L113-2 ?"], ["art. L. 124-3 du code des assurances", "assur L124-3"],
  ["« Article 1240 », Code civil", "civ 1240"], ["Article 1240. Code civil", "civ 1240"], ["l'article 1240 (Code civil)", "civ 1240"], ["article 1240 : Code civil", "civ 1240"],
  ["Article 1240, Codecivil", "civ 1240"], ["code civil : article 1240", "civ 1240"], ["articles 1240 et 1241 nouveaux du code civil", "civ 1240, civ 1241"], ["article 1240 précité du code civil", "civ 1240"],
  ["Article 1240,\nCode civil", "civ 1240"], ["art. 1240 (Civ. 2e, 3 mai 2018)", "? 1240 ?, ARRET 2e chambre civile|3 mai 2018"], ["art. 1240. Com., 8 mars 2017", "? 1240 ?, ARRET Chambre commerciale|8 mars 2017"],
  // arrêts
  ["Civ. 1re, 12 janv. 2022, n° 20-12.345", "ARRET 1re chambre civile|12 janv. 2022|20-12.345"],
  ["Cass. com., 8 mars 2017, n°15-22987", "ARRET Chambre commerciale|8 mars 2017|15-22.987"],
  ["Cass. 3e civ., 1er févr. 2020", "ARRET 3e chambre civile|1er févr. 2020"], ["Cass. ass. plén., 6 oct. 2006, n° 05-13.255", "ARRET Assemblée plénière|6 oct. 2006|05-13.255"],
  ["Civ 2, 19 juin 2003", "ARRET 2e chambre civile|19 juin 2003"], ["pourvoi n° 20-12.345", "ARRET 20-12.345"],
  ["art. 1240 ; Civ. 1re, 12 janv. 2022", "? 1240 ?, ARRET 1re chambre civile|12 janv. 2022"],
  ["art. L. 225-38 Com. 8 mars 2017", "? L225-38 ?, ARRET Chambre commerciale|8 mars 2017"], ["art. 1240 civ. Civ. 2e, 3 mai 2018", "civ 1240, ARRET 2e chambre civile|3 mai 2018"],
  ["Cour de cassation, Assemblée plénière, 6 octobre 2006, n° 05-\n13.255 »", "ARRET Assemblée plénière|6 octobre 2006|05-13.255"],
  ["Cour de cassation, 1re chambre civile, 12 janvier 2022, n° 20-12.345", "ARRET 1re chambre civile|12 janvier 2022|20-12.345"],
  ["Cour de cassation, Première chambre civile, 3 mai 2018, n° 16-26.437", "ARRET 1re chambre civile|3 mai 2018|16-26.437"],
  ["Chambre commerciale, 8 mars 2017, n° 15-22.987", "ARRET Chambre commerciale|8 mars 2017|15-22.987"], ["Cour de cassation, 2e chambre civile, 3 mai 2018", "ARRET 2e chambre civile|3 mai 2018"],
  ["Cour de cassation, Chambre sociale, 3 mai 2018. n° 16-26.437", "ARRET Chambre sociale|3 mai 2018|16-26.437"], ["Cass. com., 3 mai 2018, FS-P+B, n° 16-26.437", "ARRET Chambre commerciale|3 mai 2018|16-26.437"],
  ["Cass., 3 mai 2018, n° 16-26.437", "ARRET 3 mai 2018|16-26.437"], ["Civ. 3e, 12\njanvier 2022, n° 20-\n12.345", "ARRET 3e chambre civile|12 janvier 2022|20-12.345"],
  ["Civ. 1re, 12 janv. 2022 et l'art. 1240 cciv", "ARRET 1re chambre civile|12 janv. 2022, civ 1240"],
  // grands arrêts par leur nom, et date sans chambre
  ["l'arrêt Perruche a été brisé par la loi", "ARRET Assemblée plénière|17 nov. 2000|99-13.701"], ["(arrêt Boot shop)", "ARRET Assemblée plénière|6 oct. 2006|05-13.255"],
  ["jurisprudences Blieck et Bertrand", "ARRET Assemblée plénière|29 mars 1991|89-15.231, ARRET 2e chambre civile|19 févr. 1997|94-21.111"],
  ["arrêt Baby-Loup", "ARRET Assemblée plénière|25 juin 2014|13-28.369"], ["arrêt « Chronopost »", "ARRET Chambre commerciale|22 oct. 1996|93-18.632"], ["arrêt des Maréchaux", ""], ["arrêt Les Maréchaux", "ARRET Chambre commerciale|10 juill. 2007|06-14.768"],
  ["arrêt Perruche, Ass. plén., 17 nov. 2000", "ARRET Assemblée plénière|17 nov. 2000|99-13.701"], ["arrêt Perruche (Ass. plén., 17/11/2000, n° 99-13.701)", "ARRET Assemblée plénière|17/11/2000|99-13.701"],
  ["Civ. 1re, 3 mai 2000, arrêt Baldus", "ARRET 1re chambre civile|3 mai 2000|98-11.381"], ["arrêt Perruche du 17 novembre 2000", "ARRET Assemblée plénière|17 nov. 2000|99-13.701"],
  ["un arrêt du 6 octobre 2006", "ARRET 6 octobre 2006"], ["l'arrêt Dupont, rendu le 6 octobre 2006", "ARRET 6 octobre 2006"], ["un arrêt de principe du 6 octobre 2006", "ARRET 6 octobre 2006"],
  ["Cass. req., 13 février 1834, “Caquelard” : La cour a estimé", "ARRET Chambre des requêtes|13 février 1834"], ["l'arrêt Caquelard", "ARRET Chambre des requêtes|13 févr. 1834"],
  ["Cass., ch. réunies, 13 févr. 1930, Jand'heur", "ARRET Chambres réunies|13 févr. 1930"], ["Ch. réun., 2 déc. 1941, Franck", "ARRET Chambres réunies|2 déc. 1941"], ["Cour de cassation, chambres réunies, 2 décembre 1941", "ARRET Chambres réunies|2 décembre 1941"],
  ["arrêt Jand’heur", "ARRET Chambres réunies|13 févr. 1930"], ["arrêt Canal de Craponne", "ARRET Chambre civile|6 mars 1876"], ["Civ. 3e, 3 mai 2018, puis arrêt Mercier", "ARRET 3e chambre civile|3 mai 2018, ARRET Chambre civile|20 mai 1936"],
  ["3ème cass. ERDF 28 janvier 2015 → En l’absence de durée", "ARRET 3e chambre civile|28 janvier 2015|14-10.013"], ["3e cass., 28 janvier 2015", "ARRET 3e chambre civile|28 janvier 2015"],
  ["2ème cass. Dupont 3 mai 2018", "ARRET 2e chambre civile|3 mai 2018"], ["Cass. civ. 3e, SCI Les Lilas, 3 mai 2018, n° 17-12.345", "ARRET 3e chambre civile|3 mai 2018|17-12.345"], ["Com., Société Dupont, 8 mars 2017", "ARRET Chambre commerciale|8 mars 2017"],
  ["1ère Cass. civ. 3 mai 2018", "ARRET 1re chambre civile|3 mai 2018"], ["Ass. plén. Perruche 17 novembre 2000", "ARRET Assemblée plénière|17 novembre 2000|99-13.701"], ["Cass. a jugé le 3 mai 2018", ""], ["Cass. com. (Dupont c. Martin) 3 mai 2018", "ARRET Chambre commerciale|3 mai 2018"], ["en droit soc. Marie, 12 mars 2019", ""], ["CA Paris, 3e ch. civ., SCI X, 3 mai 2018", ""], ["la Cour de cassation juge depuis le 3 mai 2018", ""],
  ["Cass. Le juge statue le 3 mai 2018", ""], ["La Cour de cassation. Le Conseil d'État, 3 mai 2018", "CE 3 mai 2018"],
  ["art. 42 L. 10 juillet 1965", "loi:65-557 42"], ["art. 42, L. du 10 juill. 1965", "loi:65-557 42"], ["L. 10 juillet 1965, art. 42", "loi:65-557 42"], ["art. 3 de la L. du 5 juillet 1985", "loi:85-677 3"], ["art. 3 L. Badinter", "loi:85-677 3"],
  ["art. 42 L. 10/07/1965", "loi:65-557 42"], ["art. 42 L 10 juillet 1965", "loi:65-557 42"], ["art. 3 L Badinter", "loi:85-677 3"], ["art. 42 L.10 juillet 1965", "loi:65-557 42"], ["art. 1240 et 1241, L. du 5 juillet 1985", "loi:85-677 1240, loi:85-677 1241"], ["art. L. 10 C. com.", "com L10"], ["art. 5 du 3 mai 2018", "? 5 ?"],
  ["art. 55 Const.", "constitution 55"], ["art. 55 construction", "? 55 ?"],
  // juges administratif et constitutionnel
  ["CE, ass., 30 oct. 2009, Perreux, n° 298348", "CE Assemblée|30 oct. 2009|298348"], ["CE Ass. 20 octobre 1989 Nicolo", "CE Assemblée|20 octobre 1989|108243"], ["CE, sect., 3 févr. 1989, Alitalia", "CE Section|3 févr. 1989|74052"],
  ["Conseil d'État, 5ème et 6ème chambres réunies, 27/11/2026, 519471", "CE 27/11/2026|519471"], ["CE, ord., 26 août 2016, Ligue des droits de l'homme et autres, n° 402742", "CE 26 août 2016|402742"],
  ["Le Conseil d'État a jugé le 3 mai 2018", ""], ["ce 3 mai 2018 il pleut", ""], ["Règlement CE n° 1346/2000 du 29 mai 2000", ""], ["le Conseil d'État. La loi du 5 juillet 1985", ""],
  ["TC, 8 févr. 1873, Blanco", "TC 8 févr. 1873|12"], ["l'arrêt Blanco", "TC 8 févr. 1873|12"], ["CAA Paris, 7 juillet 2003, n° 01PA03752", "CAA Paris|7 juillet 2003|01PA03752"],
  ["Cons. const., 16 juill. 1971, n° 71-44 DC", "CC 16 juill. 1971|71-44 DC"], ["décision n° 71-44 DC du 16 juillet 1971", "CC 16 juillet 1971|71-44 DC"], ["2010-14/22 QPC", "CC 2010-14 QPC"], ["art. 1240 CC", "civ 1240"],
  ["CE, 3 mai 2018 ; Cass. com., 8 mars 2017, n° 15-22.987", "CE 3 mai 2018, ARRET Chambre commerciale|8 mars 2017|15-22.987"],
  // lois, ordonnances et décrets
  ["Modifié par LOI n°2026-103 du 19 février 2026 - art. 188", "loi:2026-103 188"], ["article 37 de la loi n° 91-647 du 10 juillet 1991", "loi:91-647 37"], ["L. n° 89-462 du 6 juill. 1989, art. 15", "loi:89-462 15"],
  ["loi du 10 juillet 1965, art. 42", "loi:65-557 42"], ["art. 1er de la loi de 1901", "loi:1er juillet 1901 1"], ["art. 2 (loi n° 85-677)", "loi:85-677 2"], ["art. 9 ord. n° 2016-131", "ordonnance:2016-131 9"], ["art. 12 du décret du 17 mars 1967", "decret:67-223 12"],
  ["La loi du 5 juillet 1985, article 1240 du code civil", "civ 1240"], ["art. 3 de la loi précitée", ""], ["art. 4 de la loi sur la presse", ""], ["article 49 de la Constitution de 1946", ""], ["art. 5 de la constitution de partie civile", ""],
  ["arrêt du Conseil d'État du 3 mai 2018", "CE 3 mai 2018"], ["la cour d'appel, par arrêt du 3 mars 2015", ""], ["CE, arrêt du 3 mai 2018", "CE 3 mai 2018"], ["arrêt de la CJUE du 3 mai 2018", "CJUE 3 mai 2018"], ["M. Bertrand et Uber", ""], ["le cousin Perruche", ""], ["la réunion du 6 octobre 2006", ""], ["arrêté ministériel du 3 mai 2018", ""], ["arrêté du 3 mai 2018", ""],
  // Cour de justice de l'Union, Tribunal, Cour européenne des droits de l'homme
  ["CJUE, 26 mars 2015, C More Entertainment, C-279/13", "CJUE 26 mars 2015|C-279/13"],
  ["CJCE, 31 janv. 1984, Luisi et Carbone, aff. 286/82", "CJUE 31 janv. 1984|286/82"],
  ["CEDH, 10 nov. 2015, Couderc c. France, n° 40454/07", "CEDH 10 nov. 2015|40454/07"],
  ["CEDH, gr. ch., 7 févr. 2013, Fabris c. France, req. n° 16574/08", "CEDH Grande chambre|7 févr. 2013|16574/08"],
  ["CEDH, 5e sect., 12 janv. 2017, n° 74374/14, Saumier c/ France, § 54", "CEDH 12 janv. 2017|74374/14"],
  ["CJUE, arrêts du 13 novembre 1990, Marleasing, C-106/89, point 8, du 5 octobre 2004, Pfeiffer e.a., C-397/01", "CJUE 13 novembre 1990|C-106/89, CJUE 5 octobre 2004|C-397/01"],
  ["TPICE, 17 sept. 2007, Microsoft, aff. T-201/04", "TUE 17 sept. 2007|T-201/04"],
  ["CEDH, Marckx c. Belgique, 13 juin 1979", "CEDH 13 juin 1979|6833/74"],
  ["Couderc et Hachette Filipacchi associés c. France [GC], n° 40454/07, § 99", "CEDH 40454/07"],
  ["l'arrêt Costa c. ENEL", "CJUE 15 juill. 1964|6/64"],
  ["CJUE, 20 juill. 2017, C 287-16", "CJUE 20 juill. 2017|C-287/16"],
  ["C-311/18", "CJUE C-311/18"],
  ["la CEDH du 4 novembre 1950", ""],
  ["La CEDH a condamné la France le 3 mai 2018", ""],
  ["Cour de justice de la République, le 30 octobre 1997", ""],
  ["n° RG 12/01234", ""],
  ["directive 2001/83/CE du 6 novembre 2001", ""],
  ["Cour de justice de l'Union européenne, l'arrêt rendu le 16 septembre 2014, entre les parties, par la cour d'appel", ""],
  // ne doit rien trouver
  ["la société commerciale du 3 mai 2018", ""], ["la réunion sociale, 3 mai 2018", ""], ["la responsabilité civile, 3 mai 2018", ""],
  ["arrêt de la chambre sociale du 3 mai 2018", "ARRET Chambre sociale|3 mai 2018"],
  ["art. 8 CEDH", "traite:convedh 8"], ["CEDH, art. 8", "traite:convedh 8"], ["CEDH, 3 mai 2018, X c. France", "CEDH 3 mai 2018"],
  ["art. 6 § 1 ConvEDH", "traite:convedh 6"], ["article 6 de la Convention européenne de sauvegarde des droits de l'homme et des libertés fondamentales", "traite:convedh 6"],
  ["art. 1er du Protocole n° 1 à la CEDH", "traite:p1 1"], ["art. 1er du premier protocole additionnel", "traite:p1 1"], ["art. 4 du protocole n° 7", "traite:p7 4"], ["art. 1 Prot. n° 12 CEDH", "traite:p12 1"],
  ["article 101 TFUE", "traite:tfue 101"], ["TFUE, art. 45", "traite:tfue 45"], ["article 267 du traité sur le fonctionnement de l'Union européenne", "traite:tfue 267"], ["art. 4 § 3 TUE", "traite:tue 4"], ["art. 6 du traité sur l'Union européenne", "traite:tue 6"],
  ["art. 47 de la Charte", "traite:charte 47"], ["art. 47 Charte UE", "traite:charte 47"], ["art. 1er de la Charte de l'environnement", ""],
  ["art. 4 DDHC", "traite:ddhc 4"], ["art. 16 de la Déclaration de 1789", "traite:ddhc 16"], ["art. 10 de la Déclaration universelle des droits de l'homme", ""],
  ["art. 17 § 2 du RGPD", "ue:32016R0679 17"], ["RGPD, art. 6", "ue:32016R0679 6"], ["article 6 du règlement (UE) 2016/679 du Parlement européen et du Conseil du 27 avril 2016", "ue:32016R0679 6"],
  ["art. 7 règl. (UE) n° 1215/2012", "ue:32012R1215 7"], ["art. 5 Bruxelles I bis", "ue:32012R1215 5"], ["art. 5 du règlement 44/2001", "ue:32001R0044 5"], ["art. 4 du règlement Rome II", "ue:32007R0864 4"], ["art. 13 du règlement (CEE) n° 1408/71", "ue:31971R1408 13"],
  ["art. 6 bis de la directive 2011/83/UE", "ue:32011L0083 6 bis"], ["directive (UE) 2019/771 du 20 mai 2019, article 7", "ue:32019L0771 7"], ["art. 3 de la directive 93/13/CEE du Conseil, du 5 avril 1993", "ue:31993L0013 3"], ["art. 4 de la directive « droits des consommateurs »", "ue:32011L0083 4"],
  ["art. 1 de la décision-cadre 2002/584/JAI", "ue:32002F0584 1"], ["art. 5 du règlement de copropriété", ""], ["art. 12 du règlement intérieur 2016/2017", ""], ["art. 2 de la directive 12/2011", ""],
  ["al. 8 du Préambule de 1946", "traite:preambule46 8"], ["8e alinéa du préambule de la Constitution du 27 octobre 1946", "traite:preambule46 8"], ["Préambule de 1946, al. 5", "traite:preambule46 5"], ["l'article 55 de la Constitution", "constitution 55"], ["article 3 de la loi du 5 juillet 1985", "loi:85-677 3"], ["25 CP par an", ""], ["en 2022 Civ. 1re", ""],
  ["articles 1833 à 1844 du code civil", "civ 1833→1844"], ["1833 à 1844 cciv", "civ 1833→1844"], ["art. L. 225-38 à 225-43 c. com.", "com L225-38→L225-43"], ["articles 1240 à 1244 et 1382 C. civ.", "civ 1240→1244, civ 1382"],
  ["art. L. 110-1 à R. 110-2 c. com.", "com L110-1, com R110-2"], ["articles 1 à 5 de la loi n° 85-677", "loi:85-677 1→5"], ["art. 1240 et 1241 C. civ.", "civ 1240, civ 1241"], ["C. civ., art. 1833 à 1844", "civ 1833→1844"],
  ["12 janvier 2022 civ.", ""], ["3 civilement responsables", ""], ["3 com", ""], ["645 civilisations", ""], ["500 € com.", ""], ["party 12 comme", ""], ["il part 3 fois", ""],
];
let ko = 0;
for (const [t, att] of cas) { const o = detecter(t).map(f).join(", "); if (o !== att) { ko++; console.log("KO", JSON.stringify(t), "=>", o, "| attendu", att); } }
for (const [t] of cas) for (const r of detecter(t)) if (t.slice(r.debut, r.fin) !== r.extrait) { ko++; console.log("Position fausse", t); }
const gros = "Selon l'art. 1240 C. civ., 12 personnes et 3 com. ont, en 2022, 1 234 € ; 645 cciv ".repeat(1500);
const d = Date.now(); detecter(gros); console.log(cas.length - ko + "/" + cas.length, gros.length + " car. en " + (Date.now() - d) + " ms");

const assert = require("assert"), D = require("../detecteur.js");
// Façons d'écrire chaque code. Chacune est essayée dans quatre tournures.
const FACONS = {
  civ: ["C. civ.", "cciv", "Code civ.", "CC", "C.C."], cpc: ["CPC", "C.P.C.", "NCPC", "C. pr. civ.", "C. proc. civ.", "C. de procédure civile"], cpp: ["CPP", "C.P.P.", "C. pr. pén.", "C. proc. pén.", "C. de procédure pénale"],
  cpce: ["CPCE", "C.P.C.E.", "C. pr. exéc.", "C. pr. civ. exéc.", "C. proc. civ. exéc.", "CPC exéc."], ccp: ["CCP", "C.C.P.", "C. com. publ.", "C. de la commande publique"], com: ["C. com.", "Ccom", "C. de commerce", "Code com."],
  cp: ["CP", "C.P.", "C. pén.", "NCP", "cpén"], trav: ["C. trav.", "ctrav", "CT", "C.T.", "CDT", "C. du travail", "Code trav."], cpi: ["CPI", "C.P.I.", "C. propr. intell.", "C. prop. intell."], conso: ["C. conso.", "C. consom.", "cconso", "C. de la consommation"],
  assur: ["C. assur.", "C. ass.", "C. des assurances"], mut: ["C. mut.", "C. de la mutualité"], css: ["CSS", "C.S.S.", "C. séc. soc.", "C. sécurité sociale"], cmf: ["CMF", "COMOFI", "CoMoFi", "C. mon. fin.", "C. monét. fin.", "C. monétaire et financier"],
  cgi: ["CGI", "C.G.I.", "C. G. I.", "C. gén. imp.", "C. général des impôts"], lpf: ["LPF", "L.P.F.", "Livre proc. fisc.", "L. pr. fisc.", "livre des procédures fiscales"], cibs: ["CIBS", "C.I.B.S.", "C. imp. b. et serv."],
  csp: ["CSP", "C.S.P.", "C. santé publ.", "C. sant. pub.", "C. de la santé publique"], cch: ["CCH", "C.C.H.", "C. constr. et hab.", "C. constr.", "C. constr. habit."], urb: ["C. urb.", "curb", "C. de l'urbanisme"], env: ["C. env.", "C. envir.", "C. environ.", "C. de l'environnement"],
  route: ["C. route", "C. rte", "C. de la route"], cja: ["CJA", "C.J.A.", "C. just. adm."], coj: ["COJ", "C.O.J.", "C. org. jud."], crpa: ["CRPA", "C.R.P.A.", "C. rel. publ. adm.", "C. rel. pub. et adm."], cgct: ["CGCT", "C.G.C.T.", "C. gén. coll. terr."],
  cgppp: ["CG3P", "CGPPP", "C. gén. propr. pers. publ."], cgfp: ["CGFP", "C.G.F.P.", "C. gén. fonct. publ."], casf: ["CASF", "C.A.S.F.", "C. act. soc. fam.", "C. action sociale et familles"], ceseda: ["CESEDA", "C. étrangers", "C. étr."], csi: ["CSI", "C.S.I.", "C. séc. int."],
  cjpm: ["CJPM", "C. just. pén. min.", "C. just. pén. mineurs"], rur: ["CRPM", "C. rur.", "C. rur. pêche marit.", "C. rural"], educ: ["C. éduc.", "C. de l'éducation"], patr: ["C. patr.", "C. patrim.", "C. du patrimoine"], transp: ["C. transp.", "C. des transports"],
  energ: ["C. énergie", "C. énerg.", "C. de l'énergie"], sport: ["C. sport", "C. sports", "C. du sport"], elec: ["C. élect.", "C. élec.", "C. électoral"], defense: ["C. défense", "C. déf.", "C. de la défense"], douanes: ["C. douanes", "C. douan.", "C. des douanes"],
  expro: ["C. expr.", "C. expro.", "C. expropriation", "Code de l'expropriation"], forest: ["C. for.", "C. forestier", "Code forestier"], cjf: ["CJF", "C.J.F.", "C. jur. fin."], cjm: ["CJM", "C. just. mil."], minier: ["C. minier", "Code minier"], penit: ["C. pénit.", "C. pénitentiaire"],
  cpcmr: ["CPCMR", "C. pens. civ. et mil.", "C. pens. civ. mil. retr.", "C. pens. retr."], cpmivg: ["CPMIVG", "C. pens. mil. inval.", "C. pens. mil."], postes: ["CP et CE", "CP&CE", "C. postes", "C. postes et comm. électr."], rech: ["C. rech.", "C. de la recherche"], servnat: ["C. serv. nat."],
  tour: ["C. tour.", "C. tourisme", "C. du tourisme"], voirie: ["CVR", "C. voirie rout.", "C. voirie routière"], artis: ["C. artisanat"], avia: ["C. aviation civile", "C. av. civ.", "C. aviation"], cine: ["C. cinéma", "C. cin.", "CCIA"],
  legion: ["C. légion d'honneur", "C. Lég. hon."], ports: ["C. ports mar.", "C. ports maritimes"], dometat: ["C. dom. État"], domfluv: ["C. dom. publ. fluv."], marins: ["C. pens. retr. marins"], instmon: ["C. inst. mon."], archi: ["C. déont. arch."], cfas: ["CFAS", "C. fam. aide soc."],
  cdpmm: ["CDPMM", "C. disc. pén. mar. march."], commnc: ["C. communes Nouvelle-Calédonie"], communes: ["C. communes", "C. des communes"], travmar: ["C. trav. mar.", "C. du travail maritime"],
};
let facons = 0;
for (const k of D.CODES) {
  assert.ok(FACONS[k.id], "aucune façon d'écrire essayée pour " + k.nom);
  // Formes tirées du nom : « C. pénal », « Cpénal », « CPénal », « c penal », « code pénal », « CODE PENAL ».
  const reste = k.nom.replace(/^Code (?:des |du |de la |de l'|de )?/, ""), nu = (x) => x.normalize("NFD").replace(/[\u0300-\u036f]/g, "");
  const formes = /^Code/.test(k.nom) ? ["C. " + reste, "C." + reste, "C" + reste, "C" + reste[0].toUpperCase() + reste.slice(1), "c " + nu(reste), "c" + nu(reste), "code " + reste, nu(k.nom).toUpperCase()] : [];
  for (const a of [k.nom].concat(formes, FACONS[k.id])) for (const t of [`art. L. 111-1 ${a}`, `art. L. 111-1 du ${a}`, `L. 111-1 ${a} et suite`, `${a}, art. L. 111-1`, `(${a} L. 111-1)`]) {
    facons++;
    const o = detecter(t).map(f).join(", ");
    if (o !== k.id + " L111-1") { ko++; console.log("KO", JSON.stringify(t), "=>", o, "| attendu", k.id); }
  }
}
// Surnoms des lois : aucun numéro en double, et chacun se lit dans les deux sens.
for (const [t, a] of [["LIL", "78-17"], ["loi LCEN", "2004-575"], ["LCEN", "2004-575"], ["loi Le Pors", "83-634"], ["loi MOP", "85-704"], ["loi littoral", "86-2"], ["loi Gayssot", "90-615"], ["loi Sapin I", "93-122"], ["loi Sapin 2", "2016-1691"], ["loi Sapin II", "2016-1691"],
  ["loi SRU", "2000-1208"], ["loi NRE", "2001-420"], ["loi Perben II", "2004-204"], ["loi Leonetti", "2005-370"], ["loi Claeys-Leonetti", "2016-87"], ["loi DALO", "2007-290"], ["loi LME", "2008-776"], ["loi Hamon", "2014-344"], ["loi NOTRe", "2015-991"], ["loi Travail", "2016-1088"],
  ["loi El Khomri", "2016-1088"], ["loi pour une République numérique", "2016-1321"], ["loi J21", "2016-1547"], ["loi sur le devoir de vigilance", "2017-399"], ["loi EGalim", "2018-938"], ["loi AGEC", "2020-105"], ["loi ASAP", "2020-1525"], ["loi Climat et résilience", "2021-1104"], ["loi 3DS", "2022-217"], ["loi SREN", "2024-449"],
  ["loi ALUR", "2014-366"], ["loi ELAN", "2018-1021"], ["loi Badinter", "85-677"], ["loi Pacte", "2019-486"]]) {
  for (const x of [`art. 6 de la ${t}`, `art. 6 ${t}`, `${t}, art. 6`]) {
    facons++;
    const o = detecter(x).map(f).join(", ");
    if (o !== "loi:" + a + " 6") { ko++; console.log("KO", JSON.stringify(x), "=>", o, "| attendu", a); }
  }
}
assert.strictEqual(D.detecter("art. 12 du code des marchés publics", { codeParDefaut: "civ" })[0].code, undefined, "code inconnu");
assert.strictEqual(D.detecter("art. 12 du code", { codeParDefaut: "civ" })[0].code, "civ", "code par défaut");
console.log("façons d'écrire : " + facons + " essayées");

// Abréviations de l'utilisateur
const lu = (t) => D.detecter(t, {}).map((r) => (r.type === "arret" ? (r.juridiction || "CASS") + " " + (r.pourvoi || r.date) : (r.code || "?") + " " + r.numero)).join(", ");
const v = D.configurer([{ abr: "C°", cible: "Constitution" }, { abr: "Cons.", cible: "Code de la consommation" }, { abr: "loi 85", cible: "loi n° 85-677" }, { abr: "arrêt Bérézina", cible: "Civ. 3e, 28 janvier 2015, n° 14-10.013" },
  { abr: "CdE", cible: "Conseil d'État" }, { abr: "CC", cible: "Code de commerce" }, { abr: "C.", cible: "Code civil" }, { abr: "zz", cible: "n'importe quoi" }]);
assert.deepStrictEqual(v.map((x) => x.ok), [true, true, true, true, true, true, false, false]);
for (const [t, a] of [["art. 55 C°", "constitution 55"], ["art. 55 Co", "constitution 55"], ["C°, art. 55", "constitution 55"], ["art. L. 212-1 Cons.", "conso L212-1"], ["loi 85, art. 3", "loi:85-677 3"], ["l'arrêt Berezina", "CASS 14-10.013"],
  ["CdE, 3 mai 2018, n° 223344", "CE 223344"], ["cde 3 mai 2018", ""], ["art. 1240 CC", "com 1240"], ["art. 1240 C. civ.", "civ 1240"]]) assert.strictEqual(lu(t), a, t);
// Le Préambule de 1946, texte entier ou alinéa ; un texte daté mais inconnu n'est pas un arrêt.
const lus = (t) => D.detecter(t, {}).map((r) => r.code + " " + r.numero + (r.jusqua ? "→" + r.jusqua : "")).join(", ");
const w = D.configurer([{ abr: "Préambule 46", cible: "Préambule de la Constitution du 27 octobre 1946" }, { abr: "CV", cible: "Convention de Vienne du 11 avril 1980" }]);
assert.deepStrictEqual(w, [{ ok: true, message: "Préambule de la Constitution du 27 octobre 1946" }, { ok: false, message: "Référence non comprise" }]);
for (const [t, a] of [["Préambule 46", "traite:preambule46 1→18"], ["le préambule 46.", "traite:preambule46 1→18"], ["al. 5 du Préambule 46", "traite:preambule46 5"], ["Préambule 46, al. 11", "traite:preambule46 11"], ["préambule 468", ""],
  ["le Préambule de 1946", "traite:preambule46 1→18"], ["al. 8 du Préambule de 1946", "traite:preambule46 8"], ["la Constitution du 27 octobre 1946", ""],
  ["Article 1er du Préambule de la Constitution du 27 octobre\n1946", "traite:preambule46 1"], ["article premier du Préambule de 1946", "traite:preambule46 1"], ["art. 5 du Préambule 46", "traite:preambule46 5"], ["art. 5 Préambule de la Constitution du 27 octobre 1946", "traite:preambule46 5"],
  ["art. 34 de la Constitution et Préambule de 1946", "constitution 34, traite:preambule46 1→18"], ["art. 1240 C. civ., al. 5 du Préambule de 1946", "civ 1240, traite:preambule46 5"]]) assert.strictEqual(lus(t), a, t);
for (const c of D.CODES) assert.strictEqual(D.configurer([{ abr: "zzq", cible: c.nom }])[0].message, c.nom);
// Plages : l'accent de « à » est souvent mal lu à l'écran.
for (const a of ["à", "a", "á", "â", "ä", "å", "ã", "À", "Â", "A", "à\n¤\n", "\n¤\nà", "a`"]) for (const [fin, code] of [["", undefined], [" du code civil", "civ"], [" C. civ.", "civ"]]) {
  for (const mot of ["article", "articles", "Articles", "les articles", "art."]) assert.deepStrictEqual(D.detecter(`${mot} 1240 ${a} 1244${fin}`, {}).map((r) => [r.code, r.numero, r.jusqua]), [[code, "1240", "1244"]], a + fin);
}
for (const [t, n] of [["articles L. 123-1 et A. 123-2 du code de commerce", "L123-1,A123-2"], ["articles 1240, A. 1244 du code civil", "1240,A1244"], ["article A. 123-2 du code de commerce", "A123-2"]]) assert.strictEqual(D.detecter(t, {}).map((r) => r.numero + (r.jusqua || "")).join(), n, t);
// « l'arrêt du … » : qui l'a rendu ?
const D21 = "21 janvier 2021";
for (const [t, attendu] of [
  ["l'arrêt rendu le D, entre les parties, par la cour d'appel de Paris", ""], ["l'arrêt du D de la cour d'appel de Versailles", ""], ["l'arrêt rendu le D par le tribunal judiciaire", ""],
  ["la cour d'appel de Paris, par arrêt du D, a jugé", ""], ["CASSE ET ANNULE l'arrêt rendu le D", ""], ["le pourvoi formé contre l'arrêt du D", ""],
  ["arrêt du D de la chambre sociale de la cour d'appel de Rennes", ""], ["un arrêt du D du Conseil d'État", "CE"], ["Le Conseil d'État, par un arrêt du D, juge", "CE"],
  ["un arrêt du D de la Cour de cassation", "CASS"], ["Dans un arrêt du D, la Cour de cassation", "CASS"], ["un arrêt rendu le D par la première chambre civile", "1re chambre civile"],
  ["Voir l'arrêt du D.", "inconnu"], ["arrêt du D, pourvoi n° 19-20.001", "19-20.001"],
]) assert.strictEqual(D.detecter(t.replace("D", (x, i) => t.indexOf("du D") + 3 === i || t.indexOf("le D") + 3 === i ? D21 : x).replace(/(du|le) D(?=[ ,.]|$)/, "$1 " + D21), {})
  .map((r) => (assert.strictEqual(r.date, D21), r.pourvoi || r.juridiction || r.formation || (r.jugeInconnu ? "inconnu" : "CASS"))).join(), attendu, t);
// Chambres de la Cour de cassation.
const formations = (t) => D.detecter(t, {}).map((r) => r.type === "arret" ? `${r.formation || "?"} ${r.date || ""}` : `${r.code} ${r.numero}`).join(", ");
for (const [t, f] of [["1CIV, 3 mai 2000", "1re"], ["2 Civ. 3 mai 2000", "2e"], ["3CIV 3 mai 2000", "3e"], ["2 Civ. 1re, 3 mai 2000", "1re"]]) assert.strictEqual(formations(t), f + " chambre civile 3 mai 2000", t);
const ch = [["1CIV", "1re chambre civile"], ["2CIV", "2e chambre civile"], ["3 CIV", "3e chambre civile"], ["3e CIV", "3e chambre civile"], ["C1", "1re chambre civile"], ["CO", "chambre commerciale"], ["Social", "chambre sociale"], ["CR", "chambre criminelle"], ["MX", "chambre mixte"], ["AP", "assemblée plénière"]];
const vc = D.configurer(ch.map(([abr, c]) => ({ abr, cible: "Cour de cassation, " + c })));
ch.forEach(([abr, c], i) => {
  const nom = c[0].toUpperCase() + c.slice(1);
  assert.deepStrictEqual(vc[i], { ok: true, message: "Cour de cassation, " + nom });
  for (const t of [abr + ", 3 mai 2000, n° 98-11.381", abr + " 3 mai 2000", "Cass. " + abr + ", 3 mai 2000", abr + ", Baldus, 3 mai 2000", "Voir (" + abr + ". 3 mai 2000)"]) assert.strictEqual(formations(t), nom + " 3 mai 2000", t);
});
for (const [t, f] of [["1 CIV 3 mai 2000", "1re chambre civile 3 mai 2000"], ["Civ. 3e, 3 mai 2000", "3e chambre civile 3 mai 2000"], ["ap 3 mai 2000", ""], ["co 3 mai 2000", ""], ["art. 1240 C. civ.", "civ 1240"], ["art. L. 110-1 C. com.", "com L110-1"]]) assert.strictEqual(formations(t), f, t);
for (const [cible, m] of [["Civ. 1re", "Cour de cassation, 1re chambre civile"], ["Cass. soc.", "Cour de cassation, Chambre sociale"], ["com.", "Code de commerce"], ["Cour de cassation", "Cour de cassation"]]) assert.strictEqual(D.configurer([{ abr: "zzq", cible }])[0].message, m, cible);
D.configurer([]);
assert.strictEqual(lu("art. 1240 CC"), "civ 1240");
console.log("abréviations : tout est bon");
process.exit(ko ? 1 : 0);
