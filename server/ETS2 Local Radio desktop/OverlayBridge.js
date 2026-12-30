(function (root) {
    'use strict';
    if (root.LocalRadioOverlayDesign) return;
    // Use the configured web directory's format catalogue so the player and overlay agree on genre labels.
    var displayFormats=null, formatsLoading=false, formatsRetryAt=0;
    function compatibleFormats(api) {
        return api && typeof api.load==='function' && typeof api.isReady==='function' &&
            typeof api.normalizeFormat==='function' && typeof api.formatLabel==='function';
    }
    function loadDisplayCatalog() {
        if(formatsLoading || Date.now()<formatsRetryAt)return;
        var base=baseUrl();if(!base)return;
        formatsLoading=true;
        function failed(error) {
            formatsLoading=false;formatsRetryAt=Date.now()+5000;
            if(root.console && root.console.warn)root.console.warn('Local Radio overlay: local format metadata unavailable; playback continues.',error);
        }
        function loadLocalCatalog() {
            var api=root.RadioFormats;
            if(!compatibleFormats(api)){failed('Incompatible local radio-formats.js');return;}
            try {
                // load() deduplicates concurrent requests with the regular player.
                Promise.resolve(api.load({url:base+'/lib/js/radio-formats.json'})).then(function(){
                    displayFormats=api;formatsLoading=false;formatsRetryAt=0;tick();
                },failed);
            }catch(error){failed(error);}
        }
        if(compatibleFormats(root.RadioFormats)){loadLocalCatalog();return;}
        // Older pages may not include the shared parser. Load the existing local
        // file once, without modifying main.js, HTML, filters or station records.
        if(!root.document || !root.document.createElement){failed('No document');return;}
        var script=root.document.createElement('script');
        script.src=base+'/lib/js/radio-formats.js';script.async=true;
        script.onload=function(){loadLocalCatalog();};
        script.onerror=function(){failed('Cannot load local radio-formats.js');};
        (root.document.head || root.document.documentElement).appendChild(script);
    }
    var countries = {"ad":["Andorra","Andorra"],"andorra":["Andorra","Andorra"],"ae":["الإمارات العربية المتحدة","United Arab Emirates"],"united_arab_emirates":["الإمارات العربية المتحدة","United Arab Emirates"],"united arab emirates":["الإمارات العربية المتحدة","United Arab Emirates"],"af":["افغانستان","Afghanistan"],"afghanistan":["افغانستان","Afghanistan"],"ag":["Antigua & Barbuda","Antigua & Barbuda"],"antigua_&_barbuda":["Antigua & Barbuda","Antigua & Barbuda"],"antigua & barbuda":["Antigua & Barbuda","Antigua & Barbuda"],"ai":["Anguilla","Anguilla"],"anguilla":["Anguilla","Anguilla"],"al":["Shqipëri","Albania"],"albania":["Shqipëri","Albania"],"am":["Հայաստան","Armenia"],"armenia":["Հայաստան","Armenia"],"ao":["Angola","Angola"],"angola":["Angola","Angola"],"aq":["Antarctica","Antarctica"],"antarctica":["Antarctica","Antarctica"],"ar":["Argentina","Argentina"],"argentina":["Argentina","Argentina"],"as":["American Samoa","American Samoa"],"samoa_(american)":["American Samoa","American Samoa"],"samoa (american)":["American Samoa","American Samoa"],"american_samoa":["American Samoa","American Samoa"],"american samoa":["American Samoa","American Samoa"],"at":["Österreich","Austria"],"austria":["Österreich","Austria"],"au":["Australia","Australia"],"australia":["Australia","Australia"],"aw":["Aruba","Aruba"],"aruba":["Aruba","Aruba"],"ax":["Åland Islands","Åland Islands"],"åland_islands":["Åland Islands","Åland Islands"],"åland islands":["Åland Islands","Åland Islands"],"az":["Azərbaycan","Azerbaijan"],"azerbaijan":["Azərbaycan","Azerbaijan"],"ba":["Bosna i Hercegovina","Bosnia & Herzegovina"],"bosnia_&_herzegovina":["Bosna i Hercegovina","Bosnia & Herzegovina"],"bosnia & herzegovina":["Bosna i Hercegovina","Bosnia & Herzegovina"],"bb":["Barbados","Barbados"],"barbados":["Barbados","Barbados"],"bd":["বাংলাদেশ","Bangladesh"],"bangladesh":["বাংলাদেশ","Bangladesh"],"be":["België","Belgium"],"belgium":["België","Belgium"],"bf":["Burkina Faso","Burkina Faso"],"burkina_faso":["Burkina Faso","Burkina Faso"],"burkina faso":["Burkina Faso","Burkina Faso"],"bg":["България","Bulgaria"],"bulgaria":["България","Bulgaria"],"bh":["البحرين","Bahrain"],"bahrain":["البحرين","Bahrain"],"bi":["Burundi","Burundi"],"burundi":["Burundi","Burundi"],"bj":["Benin","Benin"],"benin":["Benin","Benin"],"bl":["St. Barthélemy","St. Barthélemy"],"st_barthelemy":["St. Barthélemy","St. Barthélemy"],"st barthelemy":["St. Barthélemy","St. Barthélemy"],"st._barthélemy":["St. Barthélemy","St. Barthélemy"],"st. barthélemy":["St. Barthélemy","St. Barthélemy"],"bm":["Bermuda","Bermuda"],"bermuda":["Bermuda","Bermuda"],"bn":["Brunei","Brunei"],"brunei":["Brunei","Brunei"],"bo":["Bolivia","Bolivia"],"bolivia":["Bolivia","Bolivia"],"bq":["Caribbean Netherlands","Caribbean Netherlands"],"caribbean_nl":["Caribbean Netherlands","Caribbean Netherlands"],"caribbean nl":["Caribbean Netherlands","Caribbean Netherlands"],"caribbean_netherlands":["Caribbean Netherlands","Caribbean Netherlands"],"caribbean netherlands":["Caribbean Netherlands","Caribbean Netherlands"],"br":["Brasil","Brazil"],"brazil":["Brasil","Brazil"],"bs":["Bahamas","Bahamas"],"bahamas":["Bahamas","Bahamas"],"bt":["Bhutan","Bhutan"],"bhutan":["Bhutan","Bhutan"],"bv":["Bouvet Island","Bouvet Island"],"bouvet_island":["Bouvet Island","Bouvet Island"],"bouvet island":["Bouvet Island","Bouvet Island"],"bw":["Botswana","Botswana"],"botswana":["Botswana","Botswana"],"by":["Беларусь","Belarus"],"belarus":["Беларусь","Belarus"],"bz":["Belize","Belize"],"belize":["Belize","Belize"],"ca":["Canada","Canada"],"canada":["Canada","Canada"],"cc":["Cocos (Keeling) Islands","Cocos (Keeling) Islands"],"cocos_(keeling)_islands":["Cocos (Keeling) Islands","Cocos (Keeling) Islands"],"cocos (keeling) islands":["Cocos (Keeling) Islands","Cocos (Keeling) Islands"],"cd":["Congo - Kinshasa","Congo - Kinshasa"],"congo_(dem._rep.)":["Congo - Kinshasa","Congo - Kinshasa"],"congo (dem. rep.)":["Congo - Kinshasa","Congo - Kinshasa"],"congo_-_kinshasa":["Congo - Kinshasa","Congo - Kinshasa"],"congo - kinshasa":["Congo - Kinshasa","Congo - Kinshasa"],"cf":["Central African Republic","Central African Republic"],"central_african_rep.":["Central African Republic","Central African Republic"],"central african rep.":["Central African Republic","Central African Republic"],"central_african_republic":["Central African Republic","Central African Republic"],"central african republic":["Central African Republic","Central African Republic"],"cg":["Congo - Brazzaville","Congo - Brazzaville"],"congo_(rep.)":["Congo - Brazzaville","Congo - Brazzaville"],"congo (rep.)":["Congo - Brazzaville","Congo - Brazzaville"],"congo_-_brazzaville":["Congo - Brazzaville","Congo - Brazzaville"],"congo - brazzaville":["Congo - Brazzaville","Congo - Brazzaville"],"ch":["Schweiz","Switzerland"],"switzerland":["Schweiz","Switzerland"],"ci":["Côte d’Ivoire","Côte d’Ivoire"],"côte_d'ivoire":["Côte d’Ivoire","Côte d’Ivoire"],"côte d'ivoire":["Côte d’Ivoire","Côte d’Ivoire"],"côte_d’ivoire":["Côte d’Ivoire","Côte d’Ivoire"],"côte d’ivoire":["Côte d’Ivoire","Côte d’Ivoire"],"ck":["Cook Islands","Cook Islands"],"cook_islands":["Cook Islands","Cook Islands"],"cook islands":["Cook Islands","Cook Islands"],"cl":["Chile","Chile"],"chile":["Chile","Chile"],"cm":["Cameroon","Cameroon"],"cameroon":["Cameroon","Cameroon"],"cn":["中国","China"],"china":["中国","China"],"co":["Colombia","Colombia"],"colombia":["Colombia","Colombia"],"cr":["Costa Rica","Costa Rica"],"costa_rica":["Costa Rica","Costa Rica"],"costa rica":["Costa Rica","Costa Rica"],"cu":["Cuba","Cuba"],"cuba":["Cuba","Cuba"],"cv":["Cape Verde","Cape Verde"],"cape_verde":["Cape Verde","Cape Verde"],"cape verde":["Cape Verde","Cape Verde"],"cw":["Curaçao","Curaçao"],"curaçao":["Curaçao","Curaçao"],"cx":["Christmas Island","Christmas Island"],"christmas_island":["Christmas Island","Christmas Island"],"christmas island":["Christmas Island","Christmas Island"],"cy":["Κύπρος","Cyprus"],"cyprus":["Κύπρος","Cyprus"],"cz":["Česko","Czechia"],"czech_republic":["Česko","Czechia"],"czech republic":["Česko","Czechia"],"czechia":["Česko","Czechia"],"de":["Deutschland","Germany"],"germany":["Deutschland","Germany"],"dj":["Djibouti","Djibouti"],"djibouti":["Djibouti","Djibouti"],"dk":["Danmark","Denmark"],"denmark":["Danmark","Denmark"],"dm":["Dominica","Dominica"],"dominica":["Dominica","Dominica"],"do":["República Dominicana","Dominican Republic"],"dominican_republic":["República Dominicana","Dominican Republic"],"dominican republic":["República Dominicana","Dominican Republic"],"dz":["الجزائر","Algeria"],"algeria":["الجزائر","Algeria"],"ec":["Ecuador","Ecuador"],"ecuador":["Ecuador","Ecuador"],"ee":["Eesti","Estonia"],"estonia":["Eesti","Estonia"],"eg":["مصر","Egypt"],"egypt":["مصر","Egypt"],"eh":["Western Sahara","Western Sahara"],"western_sahara":["Western Sahara","Western Sahara"],"western sahara":["Western Sahara","Western Sahara"],"er":["Eritrea","Eritrea"],"eritrea":["Eritrea","Eritrea"],"es":["España","Spain"],"spain":["España","Spain"],"et":["ኢትዮጵያ","Ethiopia"],"ethiopia":["ኢትዮጵያ","Ethiopia"],"fi":["Suomi","Finland"],"finland":["Suomi","Finland"],"fj":["Fiji","Fiji"],"fiji":["Fiji","Fiji"],"fk":["Falkland Islands","Falkland Islands"],"falkland_islands":["Falkland Islands","Falkland Islands"],"falkland islands":["Falkland Islands","Falkland Islands"],"fm":["Micronesia","Micronesia"],"micronesia":["Micronesia","Micronesia"],"fo":["Faroe Islands","Faroe Islands"],"faroe_islands":["Faroe Islands","Faroe Islands"],"faroe islands":["Faroe Islands","Faroe Islands"],"fr":["France","France"],"france":["France","France"],"ga":["Gabon","Gabon"],"gabon":["Gabon","Gabon"],"gb":["United Kingdom","United Kingdom"],"britain_(uk)":["United Kingdom","United Kingdom"],"britain (uk)":["United Kingdom","United Kingdom"],"united_kingdom":["United Kingdom","United Kingdom"],"united kingdom":["United Kingdom","United Kingdom"],"gd":["Grenada","Grenada"],"grenada":["Grenada","Grenada"],"ge":["საქართველო","Georgia"],"georgia":["საქართველო","Georgia"],"gf":["French Guiana","French Guiana"],"french_guiana":["French Guiana","French Guiana"],"french guiana":["French Guiana","French Guiana"],"gg":["Guernsey","Guernsey"],"guernsey":["Guernsey","Guernsey"],"gh":["Ghana","Ghana"],"ghana":["Ghana","Ghana"],"gi":["Gibraltar","Gibraltar"],"gibraltar":["Gibraltar","Gibraltar"],"gl":["Greenland","Greenland"],"greenland":["Greenland","Greenland"],"gm":["Gambia","Gambia"],"gambia":["Gambia","Gambia"],"gn":["Guinea","Guinea"],"guinea":["Guinea","Guinea"],"gp":["Guadeloupe","Guadeloupe"],"guadeloupe":["Guadeloupe","Guadeloupe"],"gq":["Equatorial Guinea","Equatorial Guinea"],"equatorial_guinea":["Equatorial Guinea","Equatorial Guinea"],"equatorial guinea":["Equatorial Guinea","Equatorial Guinea"],"gr":["Ελλάδα","Greece"],"greece":["Ελλάδα","Greece"],"gs":["South Georgia & South Sandwich Islands","South Georgia & South Sandwich Islands"],"south_georgia_&_the_south_sandwich_islands":["South Georgia & South Sandwich Islands","South Georgia & South Sandwich Islands"],"south georgia & the south sandwich islands":["South Georgia & South Sandwich Islands","South Georgia & South Sandwich Islands"],"south_georgia_&_south_sandwich_islands":["South Georgia & South Sandwich Islands","South Georgia & South Sandwich Islands"],"south georgia & south sandwich islands":["South Georgia & South Sandwich Islands","South Georgia & South Sandwich Islands"],"gt":["Guatemala","Guatemala"],"guatemala":["Guatemala","Guatemala"],"gu":["Guam","Guam"],"guam":["Guam","Guam"],"gw":["Guinea-Bissau","Guinea-Bissau"],"guinea-bissau":["Guinea-Bissau","Guinea-Bissau"],"gy":["Guyana","Guyana"],"guyana":["Guyana","Guyana"],"hk":["中国香港特别行政区","Hong Kong SAR China"],"hong_kong":["中国香港特别行政区","Hong Kong SAR China"],"hong kong":["中国香港特别行政区","Hong Kong SAR China"],"hong_kong_sar_china":["中国香港特别行政区","Hong Kong SAR China"],"hong kong sar china":["中国香港特别行政区","Hong Kong SAR China"],"hm":["Heard & McDonald Islands","Heard & McDonald Islands"],"heard_island_&_mcdonald_islands":["Heard & McDonald Islands","Heard & McDonald Islands"],"heard island & mcdonald islands":["Heard & McDonald Islands","Heard & McDonald Islands"],"heard_&_mcdonald_islands":["Heard & McDonald Islands","Heard & McDonald Islands"],"heard & mcdonald islands":["Heard & McDonald Islands","Heard & McDonald Islands"],"hn":["Honduras","Honduras"],"honduras":["Honduras","Honduras"],"hr":["Hrvatska","Croatia"],"croatia":["Hrvatska","Croatia"],"ht":["Haiti","Haiti"],"haiti":["Haiti","Haiti"],"hu":["Magyarország","Hungary"],"hungary":["Magyarország","Hungary"],"id":["Indonesia","Indonesia"],"indonesia":["Indonesia","Indonesia"],"ie":["Ireland","Ireland"],"ireland":["Ireland","Ireland"],"il":["ישראל","Israel"],"israel":["ישראל","Israel"],"im":["Isle of Man","Isle of Man"],"isle_of_man":["Isle of Man","Isle of Man"],"isle of man":["Isle of Man","Isle of Man"],"in":["भारत","India"],"india":["भारत","India"],"io":["British Indian Ocean Territory","British Indian Ocean Territory"],"british_indian_ocean_territory":["British Indian Ocean Territory","British Indian Ocean Territory"],"british indian ocean territory":["British Indian Ocean Territory","British Indian Ocean Territory"],"iq":["العراق","Iraq"],"iraq":["العراق","Iraq"],"ir":["ایران","Iran"],"iran":["ایران","Iran"],"is":["Ísland","Iceland"],"iceland":["Ísland","Iceland"],"it":["Italia","Italy"],"italy":["Italia","Italy"],"je":["Jersey","Jersey"],"jersey":["Jersey","Jersey"],"jm":["Jamaica","Jamaica"],"jamaica":["Jamaica","Jamaica"],"jo":["الأردن","Jordan"],"jordan":["الأردن","Jordan"],"jp":["日本","Japan"],"japan":["日本","Japan"],"ke":["Kenya","Kenya"],"kenya":["Kenya","Kenya"],"kg":["Кыргызстан","Kyrgyzstan"],"kyrgyzstan":["Кыргызстан","Kyrgyzstan"],"kh":["កម្ពុជា","Cambodia"],"cambodia":["កម្ពុជា","Cambodia"],"ki":["Kiribati","Kiribati"],"kiribati":["Kiribati","Kiribati"],"km":["Comoros","Comoros"],"comoros":["Comoros","Comoros"],"kn":["St. Kitts & Nevis","St. Kitts & Nevis"],"st_kitts_&_nevis":["St. Kitts & Nevis","St. Kitts & Nevis"],"st kitts & nevis":["St. Kitts & Nevis","St. Kitts & Nevis"],"st._kitts_&_nevis":["St. Kitts & Nevis","St. Kitts & Nevis"],"st. kitts & nevis":["St. Kitts & Nevis","St. Kitts & Nevis"],"kp":["North Korea","North Korea"],"korea_(north)":["North Korea","North Korea"],"korea (north)":["North Korea","North Korea"],"north_korea":["North Korea","North Korea"],"north korea":["North Korea","North Korea"],"kr":["대한민국","South Korea"],"korea_(south)":["대한민국","South Korea"],"korea (south)":["대한민국","South Korea"],"south_korea":["대한민국","South Korea"],"south korea":["대한민국","South Korea"],"kw":["الكويت","Kuwait"],"kuwait":["الكويت","Kuwait"],"ky":["Cayman Islands","Cayman Islands"],"cayman_islands":["Cayman Islands","Cayman Islands"],"cayman islands":["Cayman Islands","Cayman Islands"],"kz":["Қазақстан","Kazakhstan"],"kazakhstan":["Қазақстан","Kazakhstan"],"la":["ລາວ","Laos"],"laos":["ລາວ","Laos"],"lb":["لبنان","Lebanon"],"lebanon":["لبنان","Lebanon"],"lc":["St. Lucia","St. Lucia"],"st_lucia":["St. Lucia","St. Lucia"],"st lucia":["St. Lucia","St. Lucia"],"st._lucia":["St. Lucia","St. Lucia"],"st. lucia":["St. Lucia","St. Lucia"],"li":["Liechtenstein","Liechtenstein"],"liechtenstein":["Liechtenstein","Liechtenstein"],"lk":["ශ්‍රී ලංකාව","Sri Lanka"],"sri_lanka":["ශ්‍රී ලංකාව","Sri Lanka"],"sri lanka":["ශ්‍රී ලංකාව","Sri Lanka"],"lr":["Liberia","Liberia"],"liberia":["Liberia","Liberia"],"ls":["Lesotho","Lesotho"],"lesotho":["Lesotho","Lesotho"],"lt":["Lietuva","Lithuania"],"lithuania":["Lietuva","Lithuania"],"lu":["Lëtzebuerg","Luxembourg"],"luxembourg":["Lëtzebuerg","Luxembourg"],"lv":["Latvija","Latvia"],"latvia":["Latvija","Latvia"],"ly":["ليبيا","Libya"],"libya":["ليبيا","Libya"],"ma":["المغرب","Morocco"],"morocco":["المغرب","Morocco"],"mc":["Monaco","Monaco"],"monaco":["Monaco","Monaco"],"md":["Republica Moldova","Moldova"],"moldova":["Republica Moldova","Moldova"],"me":["Црна Гора","Montenegro"],"montenegro":["Црна Гора","Montenegro"],"mf":["St. Martin","St. Martin"],"st_martin_(french)":["St. Martin","St. Martin"],"st martin (french)":["St. Martin","St. Martin"],"st._martin":["St. Martin","St. Martin"],"st. martin":["St. Martin","St. Martin"],"mg":["Madagasikara","Madagascar"],"madagascar":["Madagasikara","Madagascar"],"mh":["Marshall Islands","Marshall Islands"],"marshall_islands":["Marshall Islands","Marshall Islands"],"marshall islands":["Marshall Islands","Marshall Islands"],"mk":["Северна Македонија","North Macedonia"],"north_macedonia":["Северна Македонија","North Macedonia"],"north macedonia":["Северна Македонија","North Macedonia"],"ml":["Mali","Mali"],"mali":["Mali","Mali"],"mm":["မြန်မာ","Myanmar (Burma)"],"myanmar_(burma)":["မြန်မာ","Myanmar (Burma)"],"myanmar (burma)":["မြန်မာ","Myanmar (Burma)"],"mn":["Монгол","Mongolia"],"mongolia":["Монгол","Mongolia"],"mo":["Macao SAR China","Macao SAR China"],"macau":["Macao SAR China","Macao SAR China"],"macao_sar_china":["Macao SAR China","Macao SAR China"],"macao sar china":["Macao SAR China","Macao SAR China"],"mp":["Northern Mariana Islands","Northern Mariana Islands"],"northern_mariana_islands":["Northern Mariana Islands","Northern Mariana Islands"],"northern mariana islands":["Northern Mariana Islands","Northern Mariana Islands"],"mq":["Martinique","Martinique"],"martinique":["Martinique","Martinique"],"mr":["Mauritania","Mauritania"],"mauritania":["Mauritania","Mauritania"],"ms":["Montserrat","Montserrat"],"montserrat":["Montserrat","Montserrat"],"mt":["Malta","Malta"],"malta":["Malta","Malta"],"mu":["Mauritius","Mauritius"],"mauritius":["Mauritius","Mauritius"],"mv":["Maldives","Maldives"],"maldives":["Maldives","Maldives"],"mw":["Malawi","Malawi"],"malawi":["Malawi","Malawi"],"mx":["México","Mexico"],"mexico":["México","Mexico"],"my":["Malaysia","Malaysia"],"malaysia":["Malaysia","Malaysia"],"mz":["Moçambique","Mozambique"],"mozambique":["Moçambique","Mozambique"],"na":["Namibia","Namibia"],"namibia":["Namibia","Namibia"],"nc":["New Caledonia","New Caledonia"],"new_caledonia":["New Caledonia","New Caledonia"],"new caledonia":["New Caledonia","New Caledonia"],"ne":["Niger","Niger"],"niger":["Niger","Niger"],"nf":["Norfolk Island","Norfolk Island"],"norfolk_island":["Norfolk Island","Norfolk Island"],"norfolk island":["Norfolk Island","Norfolk Island"],"ng":["Nigeria","Nigeria"],"nigeria":["Nigeria","Nigeria"],"ni":["Nicaragua","Nicaragua"],"nicaragua":["Nicaragua","Nicaragua"],"nl":["Nederland","Netherlands"],"netherlands":["Nederland","Netherlands"],"no":["Norge","Norway"],"norway":["Norge","Norway"],"np":["नेपाल","Nepal"],"nepal":["नेपाल","Nepal"],"nr":["Nauru","Nauru"],"nauru":["Nauru","Nauru"],"nu":["Niue","Niue"],"niue":["Niue","Niue"],"nz":["New Zealand","New Zealand"],"new_zealand":["New Zealand","New Zealand"],"new zealand":["New Zealand","New Zealand"],"om":["عُمان","Oman"],"oman":["عُمان","Oman"],"pa":["Panamá","Panama"],"panama":["Panamá","Panama"],"pe":["Perú","Peru"],"peru":["Perú","Peru"],"pf":["French Polynesia","French Polynesia"],"french_polynesia":["French Polynesia","French Polynesia"],"french polynesia":["French Polynesia","French Polynesia"],"pg":["Papua New Guinea","Papua New Guinea"],"papua_new_guinea":["Papua New Guinea","Papua New Guinea"],"papua new guinea":["Papua New Guinea","Papua New Guinea"],"ph":["Pilipinas","Philippines"],"philippines":["Pilipinas","Philippines"],"pk":["پاکستان","Pakistan"],"pakistan":["پاکستان","Pakistan"],"pl":["Polska","Poland"],"poland":["Polska","Poland"],"pm":["St. Pierre & Miquelon","St. Pierre & Miquelon"],"st_pierre_&_miquelon":["St. Pierre & Miquelon","St. Pierre & Miquelon"],"st pierre & miquelon":["St. Pierre & Miquelon","St. Pierre & Miquelon"],"st._pierre_&_miquelon":["St. Pierre & Miquelon","St. Pierre & Miquelon"],"st. pierre & miquelon":["St. Pierre & Miquelon","St. Pierre & Miquelon"],"pn":["Pitcairn Islands","Pitcairn Islands"],"pitcairn":["Pitcairn Islands","Pitcairn Islands"],"pitcairn_islands":["Pitcairn Islands","Pitcairn Islands"],"pitcairn islands":["Pitcairn Islands","Pitcairn Islands"],"pr":["Puerto Rico","Puerto Rico"],"puerto_rico":["Puerto Rico","Puerto Rico"],"puerto rico":["Puerto Rico","Puerto Rico"],"ps":["Palestinian Territories","Palestinian Territories"],"palestine":["Palestinian Territories","Palestinian Territories"],"palestinian_territories":["Palestinian Territories","Palestinian Territories"],"palestinian territories":["Palestinian Territories","Palestinian Territories"],"pt":["Portugal","Portugal"],"portugal":["Portugal","Portugal"],"pw":["Palau","Palau"],"palau":["Palau","Palau"],"py":["Paraguay","Paraguay"],"paraguay":["Paraguay","Paraguay"],"qa":["قطر","Qatar"],"qatar":["قطر","Qatar"],"re":["Réunion","Réunion"],"réunion":["Réunion","Réunion"],"ro":["România","Romania"],"romania":["România","Romania"],"rs":["Србија","Serbia"],"serbia":["Србија","Serbia"],"ru":["Россия","Russia"],"russia":["Россия","Russia"],"rw":["Rwanda","Rwanda"],"rwanda":["Rwanda","Rwanda"],"sa":["المملكة العربية السعودية","Saudi Arabia"],"saudi_arabia":["المملكة العربية السعودية","Saudi Arabia"],"saudi arabia":["المملكة العربية السعودية","Saudi Arabia"],"sb":["Solomon Islands","Solomon Islands"],"solomon_islands":["Solomon Islands","Solomon Islands"],"solomon islands":["Solomon Islands","Solomon Islands"],"sc":["Seychelles","Seychelles"],"seychelles":["Seychelles","Seychelles"],"sd":["Sudan","Sudan"],"sudan":["Sudan","Sudan"],"se":["Sverige","Sweden"],"sweden":["Sverige","Sweden"],"sg":["Singapore","Singapore"],"singapore":["Singapore","Singapore"],"sh":["St. Helena","St. Helena"],"st_helena":["St. Helena","St. Helena"],"st helena":["St. Helena","St. Helena"],"st._helena":["St. Helena","St. Helena"],"st. helena":["St. Helena","St. Helena"],"si":["Slovenija","Slovenia"],"slovenia":["Slovenija","Slovenia"],"sj":["Svalbard & Jan Mayen","Svalbard & Jan Mayen"],"svalbard_&_jan_mayen":["Svalbard & Jan Mayen","Svalbard & Jan Mayen"],"svalbard & jan mayen":["Svalbard & Jan Mayen","Svalbard & Jan Mayen"],"sk":["Slovensko","Slovakia"],"slovakia":["Slovensko","Slovakia"],"sl":["Sierra Leone","Sierra Leone"],"sierra_leone":["Sierra Leone","Sierra Leone"],"sierra leone":["Sierra Leone","Sierra Leone"],"sm":["San Marino","San Marino"],"san_marino":["San Marino","San Marino"],"san marino":["San Marino","San Marino"],"sn":["Sénégal","Senegal"],"senegal":["Sénégal","Senegal"],"so":["Soomaaliya","Somalia"],"somalia":["Soomaaliya","Somalia"],"sr":["Suriname","Suriname"],"suriname":["Suriname","Suriname"],"ss":["South Sudan","South Sudan"],"south_sudan":["South Sudan","South Sudan"],"south sudan":["South Sudan","South Sudan"],"st":["São Tomé & Príncipe","São Tomé & Príncipe"],"sao_tome_&_principe":["São Tomé & Príncipe","São Tomé & Príncipe"],"sao tome & principe":["São Tomé & Príncipe","São Tomé & Príncipe"],"são_tomé_&_príncipe":["São Tomé & Príncipe","São Tomé & Príncipe"],"são tomé & príncipe":["São Tomé & Príncipe","São Tomé & Príncipe"],"sv":["El Salvador","El Salvador"],"el_salvador":["El Salvador","El Salvador"],"el salvador":["El Salvador","El Salvador"],"sx":["Sint Maarten","Sint Maarten"],"st_maarten_(dutch)":["Sint Maarten","Sint Maarten"],"st maarten (dutch)":["Sint Maarten","Sint Maarten"],"sint_maarten":["Sint Maarten","Sint Maarten"],"sint maarten":["Sint Maarten","Sint Maarten"],"sy":["سوريا","Syria"],"syria":["سوريا","Syria"],"sz":["Eswatini","Eswatini"],"eswatini_(swaziland)":["Eswatini","Eswatini"],"eswatini (swaziland)":["Eswatini","Eswatini"],"eswatini":["Eswatini","Eswatini"],"tc":["Turks & Caicos Islands","Turks & Caicos Islands"],"turks_&_caicos_is":["Turks & Caicos Islands","Turks & Caicos Islands"],"turks & caicos is":["Turks & Caicos Islands","Turks & Caicos Islands"],"turks_&_caicos_islands":["Turks & Caicos Islands","Turks & Caicos Islands"],"turks & caicos islands":["Turks & Caicos Islands","Turks & Caicos Islands"],"td":["Chad","Chad"],"chad":["Chad","Chad"],"tf":["French Southern Territories","French Southern Territories"],"french_s._terr.":["French Southern Territories","French Southern Territories"],"french s. terr.":["French Southern Territories","French Southern Territories"],"french_southern_territories":["French Southern Territories","French Southern Territories"],"french southern territories":["French Southern Territories","French Southern Territories"],"tg":["Togo","Togo"],"togo":["Togo","Togo"],"th":["ไทย","Thailand"],"thailand":["ไทย","Thailand"],"tj":["Тоҷикистон","Tajikistan"],"tajikistan":["Тоҷикистон","Tajikistan"],"tk":["Tokelau","Tokelau"],"tokelau":["Tokelau","Tokelau"],"tl":["Timor-Leste","Timor-Leste"],"east_timor":["Timor-Leste","Timor-Leste"],"east timor":["Timor-Leste","Timor-Leste"],"timor-leste":["Timor-Leste","Timor-Leste"],"tm":["Turkmenistan","Turkmenistan"],"turkmenistan":["Turkmenistan","Turkmenistan"],"tn":["تونس","Tunisia"],"tunisia":["تونس","Tunisia"],"to":["Tonga","Tonga"],"tonga":["Tonga","Tonga"],"tr":["Türkiye","Türkiye"],"turkey":["Türkiye","Türkiye"],"türkiye":["Türkiye","Türkiye"],"tt":["Trinidad & Tobago","Trinidad & Tobago"],"trinidad_&_tobago":["Trinidad & Tobago","Trinidad & Tobago"],"trinidad & tobago":["Trinidad & Tobago","Trinidad & Tobago"],"tv":["Tuvalu","Tuvalu"],"tuvalu":["Tuvalu","Tuvalu"],"tw":["台湾","Taiwan"],"taiwan":["台湾","Taiwan"],"tz":["Tanzania","Tanzania"],"tanzania":["Tanzania","Tanzania"],"ua":["Україна","Ukraine"],"ukraine":["Україна","Ukraine"],"ug":["Uganda","Uganda"],"uganda":["Uganda","Uganda"],"um":["U.S. Outlying Islands","U.S. Outlying Islands"],"us_minor_outlying_islands":["U.S. Outlying Islands","U.S. Outlying Islands"],"us minor outlying islands":["U.S. Outlying Islands","U.S. Outlying Islands"],"u.s._outlying_islands":["U.S. Outlying Islands","U.S. Outlying Islands"],"u.s. outlying islands":["U.S. Outlying Islands","U.S. Outlying Islands"],"us":["United States","United States"],"united_states":["United States","United States"],"united states":["United States","United States"],"uy":["Uruguay","Uruguay"],"uruguay":["Uruguay","Uruguay"],"uz":["Oʻzbekiston","Uzbekistan"],"uzbekistan":["Oʻzbekiston","Uzbekistan"],"va":["Città del Vaticano","Vatican City"],"vatican_city":["Città del Vaticano","Vatican City"],"vatican city":["Città del Vaticano","Vatican City"],"vc":["St. Vincent & Grenadines","St. Vincent & Grenadines"],"st_vincent":["St. Vincent & Grenadines","St. Vincent & Grenadines"],"st vincent":["St. Vincent & Grenadines","St. Vincent & Grenadines"],"st._vincent_&_grenadines":["St. Vincent & Grenadines","St. Vincent & Grenadines"],"st. vincent & grenadines":["St. Vincent & Grenadines","St. Vincent & Grenadines"],"ve":["Venezuela","Venezuela"],"venezuela":["Venezuela","Venezuela"],"vg":["British Virgin Islands","British Virgin Islands"],"virgin_islands_(uk)":["British Virgin Islands","British Virgin Islands"],"virgin islands (uk)":["British Virgin Islands","British Virgin Islands"],"british_virgin_islands":["British Virgin Islands","British Virgin Islands"],"british virgin islands":["British Virgin Islands","British Virgin Islands"],"vi":["U.S. Virgin Islands","U.S. Virgin Islands"],"virgin_islands_(us)":["U.S. Virgin Islands","U.S. Virgin Islands"],"virgin islands (us)":["U.S. Virgin Islands","U.S. Virgin Islands"],"u.s._virgin_islands":["U.S. Virgin Islands","U.S. Virgin Islands"],"u.s. virgin islands":["U.S. Virgin Islands","U.S. Virgin Islands"],"vn":["Việt Nam","Vietnam"],"vietnam":["Việt Nam","Vietnam"],"vu":["Vanuatu","Vanuatu"],"vanuatu":["Vanuatu","Vanuatu"],"wf":["Wallis & Futuna","Wallis & Futuna"],"wallis_&_futuna":["Wallis & Futuna","Wallis & Futuna"],"wallis & futuna":["Wallis & Futuna","Wallis & Futuna"],"ws":["Samoa","Samoa"],"samoa_(western)":["Samoa","Samoa"],"samoa (western)":["Samoa","Samoa"],"samoa":["Samoa","Samoa"],"ye":["اليمن","Yemen"],"yemen":["اليمن","Yemen"],"yt":["Mayotte","Mayotte"],"mayotte":["Mayotte","Mayotte"],"za":["South Africa","South Africa"],"south_africa":["South Africa","South Africa"],"south africa":["South Africa","South Africa"],"zm":["Zambia","Zambia"],"zambia":["Zambia","Zambia"],"zw":["Zimbabwe","Zimbabwe"],"zimbabwe":["Zimbabwe","Zimbabwe"],"uk":["United Kingdom","United Kingdom"],"england":["United Kingdom","United Kingdom"],"scotland":["United Kingdom","United Kingdom"],"wales":["United Kingdom","United Kingdom"]};
    var last = '', sentAt = 0, busy = false, pending = null, sequence = 0;
    var objects = typeof WeakMap !== 'undefined' ? new WeakMap() : null, nextId = 1;
    var letter, latin;
    try { letter = new RegExp('\\p{Letter}', 'u'); latin = new RegExp('\\p{Script=Latin}', 'u'); } catch (e) {}
    function stationFrequency(value) {
        if (typeof value !== 'number' && typeof value !== 'string') return '';
        if (typeof value === 'number' && (!isFinite(value) || value <= 0)) return '';
        var raw = String(value).trim();
        if (!/^[0-9]+(?:\.[0-9]+)?$/.test(raw)) return '';
        var parts = raw.split('.');
        var whole = parts[0].replace(/^0+/, '') || '0';
        var fraction = (parts[1] || '').replace(/0+$/, '');
        var result = whole + (fraction ? '.' + fraction : '');
        return result === '0' ? '' : result;
    }
    // Standard abbreviations only; these map supplied state names, never station identities.
    var stateNames = {
        'alabama':'AL','alaska':'AK','arizona':'AZ','arkansas':'AR','california':'CA',
        'colorado':'CO','connecticut':'CT','delaware':'DE','florida':'FL','georgia':'GA',
        'hawaii':'HI','idaho':'ID','illinois':'IL','indiana':'IN','iowa':'IA','kansas':'KS',
        'kentucky':'KY','louisiana':'LA','maine':'ME','maryland':'MD','massachusetts':'MA',
        'michigan':'MI','minnesota':'MN','mississippi':'MS','missouri':'MO','montana':'MT',
        'nebraska':'NE','nevada':'NV','new hampshire':'NH','new jersey':'NJ','new mexico':'NM',
        'new york':'NY','north carolina':'NC','north dakota':'ND','ohio':'OH','oklahoma':'OK',
        'oregon':'OR','pennsylvania':'PA','rhode island':'RI','south carolina':'SC',
        'south dakota':'SD','tennessee':'TN','texas':'TX','utah':'UT','vermont':'VT',
        'virginia':'VA','washington':'WA','west virginia':'WV','wisconsin':'WI','wyoming':'WY',
        'district of columbia':'DC','puerto rico':'PR'
    };
    function stateCode(value) {
        var supplied = text(value);
        if (/^[A-Za-z]{2}$/.test(supplied)) return supplied.toUpperCase();
        var explicit = /^US[-_]([A-Za-z]{2})$/i.exec(supplied);
        return explicit ? explicit[1].toUpperCase() : stateNames[supplied.toLowerCase()] || '';
    }
    function stationLocation(station, area) {
        var city = text(station.city || area.name || area.name_english);
        var state = stateCode(station.state) || stateCode(area.state);
        var explicit = /^US[-_]([A-Za-z]{2})$/i.exec(text(area.code));
        if (!state && explicit) state = explicit[1].toUpperCase();
        var suppliedSuffix = /^(.*),\s*([^,]+)$/.exec(city);
        if (suppliedSuffix) {
            var suffixCode = stateCode(suppliedSuffix[2]);
            if (suffixCode && (!state || suffixCode === state)) {
                city = suppliedSuffix[1];state = suffixCode;
            }
        }
        return city ? city + (state ? ', ' + state : '') : state;
    }
    function stationHdChannel(station) {
        var explicit = station.hd != null ? station.hd : station.subchannel;
        var field = /^(?:HD\s*-?\s*)?([1-4])$/i.exec(String(explicit == null ? '' : explicit).trim());
        var named = /(?:^|[^A-Za-z0-9])HD\s*-?\s*([1-4])\b/i.exec(typeof station.name === 'string' ? station.name : '');
        var channel = field ? Number(field[1]) : named ? Number(named[1]) : 0;
        return channel >= 1 && channel <= 4 ? channel : 0;
    }

    function text(v) { return typeof v === 'string' ? v.replace(/[\x00-\x1f\x7f]/g, '').trim() : ''; }
    function nonLatin(s) {
        if (letter) return Array.from(s).some(function (c) { return letter.test(c) && !latin.test(c); });
        return /[\u0370-\u052f\u0590-\u08ff\u0900-\u1cff\u2c80-\u2cff\u3040-\u30ff\u3400-\u9fff\uac00-\ud7af]/.test(s);
    }
    function english(primary, alternative) { return nonLatin(primary) ? text(alternative) : ''; }
    function country(area, key) {
        if (text(area.country_name)) return [text(area.country_name), text(area.country_name_english)];
        var code = text(area.country_code || area.iso || area.code).toLowerCase().split(/[-_]/)[0];
        var pair = countries[code] || countries[text(key).toLowerCase()];
        return pair || ['', '']; // Never mistake a reception anchor for a country.
    }
    function identity(station, key) {
        if (!station) return '';
        if (objects) { if (!objects.has(station)) objects.set(station, nextId++); return key + ':' + objects.get(station); }
        var list = root.stations && root.stations[key];
        return key + ':' + (list ? list.indexOf(station) : -1) + ':' + text(station.name) + ':' + text(station.logo);
    }
    function safeCall(name, args) {
        try { return typeof root[name] === 'function' ? root[name].apply(root, args || []) : null; } catch (e) { return null; }
    }
    function format(station) {
        if(!displayFormats)loadDisplayCatalog();
        try {
            if (!station || !Array.isArray(station.format) || !displayFormats || !displayFormats.isReady()) return '';
            var suppliedFormat = station.format.length > 2 ? [station.format[0], station.format[station.format.length-1]] : station.format;
            if (suppliedFormat.length === 2 && (suppliedFormat[1] == null || (typeof suppliedFormat[1] === 'string' && !suppliedFormat[1].trim()))) suppliedFormat = [suppliedFormat[0]];
            var canonical = displayFormats.normalizeFormat(suppliedFormat);
            if (canonical && canonical[0] === 'public_radio' && canonical.length === 2 && canonical[1] === 'news_talk') {
                return displayFormats.formatLabel([canonical[0]], {locale:'en'}) || 'Public Radio';
            }
            if (!canonical) return '';
            return displayFormats.formatLabel(canonical, {locale:'en', includeCategory:canonical.length === 1}) || '';
        } catch (e) { return ''; }
    }
    var localLogos = false;
    function logoUrl(value) {
        value=text(value); if(!value)return '';
        if(!localLogos) { var full=safeCall('getFullLogoUrl',[value]); if(typeof full==='string' && full.trim())value=full.trim(); }
        try { return new URL(value,root.document && root.document.baseURI || root.location.href).href; }
        catch(e) { return value; }
    }
    var preloadKey='', preloadList=[], preloadOffset=0, preloadBusy=false, preloadTime=0;
    function warmLogos() {
        if(root.controlRemote===true)return;
        if(preloadBusy || Date.now()-preloadTime<500)return;
        var key=text(root.g_current_country), list=root.stations && root.stations[key];
        if(!Array.isArray(list))return;
        var urls=[],seen=Object.create(null), active=safeCall('currentStationRecord') || root.g_current_station;
        function add(s) { var u=s && logoUrl(s.logo); if(u && !seen[u]){seen[u]=true;urls.push(u);} }
        add(active);
        var index=list.indexOf(active);
        // Next/previous first, then the whole active reception area (also before world entry).
        if(index>=0) {add(list[(index+1)%list.length]);add(list[(index+list.length-1)%list.length]);}
        list.forEach(function(s){if(urls.length<128)add(s);});
        // Station switches change priority, not the area's preload generation.
        // Finish the pending batches instead of restarting at the first batch.
        var next=key+'|'+urls.slice().sort().join('\n'), now=Date.now();
        if(next!==preloadKey) {preloadKey=next;preloadList=urls;preloadOffset=0;}
        if(preloadBusy || now-preloadTime<500)return;
        if(preloadOffset>=preloadList.length) {if(now-preloadTime<30000)return;preloadOffset=0;}
        var batch=[],size=0;
        while(preloadOffset<preloadList.length && batch.length<32) {
            var u=preloadList[preloadOffset++]; if(u.length>2048)continue;
            if(size+u.length>10000){preloadOffset--;break;} batch.push(u);size+=u.length;
        }
        if(!batch.length)return;
        var base=baseUrl();if(!base)return;
        var xhr=new XMLHttpRequest(), start=preloadOffset-batch.length;
        preloadBusy=true;preloadTime=now;
        xhr.open('POST',base+'/overlay-design-v1/state',true);xhr.timeout=2500;
        xhr.setRequestHeader('Content-Type','application/json');xhr.setRequestHeader('X-LocalRadio-Overlay',root.__localRadioOverlayToken || '');
        xhr.onloadend=function(){preloadBusy=false;if(xhr.status<200 || xhr.status>=300)preloadOffset=Math.min(preloadOffset,start);};
        xhr.send(JSON.stringify({game:text(root.g_game),mode:'station',preloadOnly:true,logoHints:batch}));
    }

    // Successful favourite changes are represented only by the existing star.
    // Resolve labels at call time so changing Local Radio's language takes effect
    // immediately; previous-language notices must not reappear after a reload.
    function isFavouriteSuccessNotice(message) {
        if(typeof message!=='string' || !message)return false;
        if(['added','removed'].some(function(key){
            var label=safeCall('favouriteText',[key]);
            return typeof label==='string' && label===message;
        }))return true;
        var messages=root.LocalRadioFavouriteMessages;
        return !!messages && Object.keys(messages).some(function(language){
            var row=messages[language];return row && (row.added===message || row.removed===message);
        });
    }
    function clearFavouriteSuccessNotice() {
        var previous=root.g_favourite_overlay_notice;
        if(previous && isFavouriteSuccessNotice(previous.text))root.g_favourite_overlay_notice=null;
        var snackbar=root.document && root.document.getElementById('snackbar');
        if(snackbar && isFavouriteSuccessNotice(snackbar.textContent)) {
            snackbar.classList.remove('show');snackbar.textContent='';
        }
    }
    function installStarOnlyFavouriteFeedback() {
        var original=root.showFavouriteNotice;
        if(typeof original==='function' && !original.__localRadioStarOnlyFeedback) {
            function feedback(message) {
                if(!isFavouriteSuccessNotice(message))return original.apply(this,arguments);
                clearFavouriteSuccessNotice();
                // Publish the authoritative favourite flag without creating a
                // notice ID or a new visibility/timer event in the renderer.
                tick();
            }
            feedback.__localRadioStarOnlyFeedback=true;
            root.showFavouriteNotice=feedback;
        }
        clearFavouriteSuccessNotice();
    }

    var bridgeSession=Date.now().toString(36)+'-'+Math.random().toString(36).slice(2);
    var acknowledgedStationSelection=0;
    function getState() {
        var game = text(root.g_game).toLowerCase();
        if (game !== 'ats' && game !== 'ets2') return null;
        if (root.controlRemote === true) return null;
        var playback = safeCall('getOverlayPlayback');
        var session = playback || safeCall('getOverlayStationSession');
        var engine = root.__LR_ENGINE;
        var station = session ? session.station : safeCall('currentStationRecord') || root.g_current_station || null;
        var separator = station && safeCall('isRadioSeparator',[station]) === true;
        var key = text(session ? session.country : root.g_current_country), area = (root.country_properties || {})[key] || {};
        var frequencyMode = game === 'ats' && safeCall('isFrequencyMode') === true;
        var world = root.g_radio_world_ready === true;
        var worldEpoch=bridgeSession+':'+(safeCall('getOverlayWorldRevision') || 0);
        var noSignal = !world || !station || (!separator && game === 'ats' && root.g_frequency_no_signal === true);
        var reception = station ? safeCall('getStoredStationReception', [key, station]) : null;
        if (!playback && reception && reception.available === false) noSignal = true;
        var m = {game:game, worldReady:world, worldEpoch:worldEpoch, mode:frequencyMode ? 'frequency' : 'station', stationId:identity(station,key),
            primaryName:'', englishName:'', frequency:'', bandLabel:'', hdNumber:0, formatPrimary:'', formatEnglish:'',
            locationPrimary:'', locationEnglish:'', callsign:'', countryPrimary:'', countryEnglish:'',
            signalLevel:null, signalKind:'', logo:'', sourceId:bridgeSession, playbackStartedAt:playback ? playback.startedAt : 0,
            engineClient:engine ? text(engine.client) : '', engineEpoch:engine ? text(engine.epoch) : '',
            status:!world ? 'hidden' : noSignal ? 'no-signal' : 'playing',
            statusText:/^de\b/i.test(text(root.g_language)) ? 'Kein Signal' : 'No signal'};
        // A gap carries a selection revision only when the driver changes its band.
        var gap = world && safeCall('receptionGapDisplay');
        if (gap) {
            m.status='no-signal'; m.statusText=gap.name; m.bandLabel=gap.band;
            m.stationId='gap:'+(gap.band||game); m.logo=gap.logo;
            if(gap.stationSelection>acknowledgedStationSelection)m.stationSelection=gap.stationSelection;
            return m;
        }
        if (!station || (world && noSignal)) { m.stationId=''; return m; }
        var stationSelection=safeCall('getOverlayStationSelection',[station,key]);
        if(stationSelection>acknowledgedStationSelection)m.stationSelection=stationSelection;
        // Keep the original name byte-for-byte as a JavaScript string. No display aliases.
        m.primaryName = typeof station.name === 'string' ? station.name : '';
        m.logo = logoUrl(station.logo);
        if (separator) {
            m.songTitle = '';
            return m;
        }
        m.isFavourite = safeCall('isFavouriteStation',[key,station]) === true;
        var notice=root.g_favourite_overlay_notice;
        var showNotice=notice && notice.until>Date.now() && !isFavouriteSuccessNotice(notice.text);
        m.noticeText=showNotice?notice.text:'';
        m.noticeId=showNotice?notice.id:'';
        m.frequency = stationFrequency(station.frequency);
        var suppliedBand = text(station.band).toUpperCase();
        var wx = safeCall('isWxStation',[station]) === true || /^(WX|NOAA|WEATHER)$/.test(suppliedBand) || station.wx === true || station.weather === true ||
            [station.type,station.serviceType,station.service_type].some(function(value){return /^(WX|NOAA|WEATHER)$/i.test(text(value));});
        m.bandLabel = wx ? 'WX' : suppliedBand === 'AM' || suppliedBand === 'FM' ? suppliedBand : '';
        var hdChannel = wx ? 0 : stationHdChannel(station);
        m.hdNumber = hdChannel >= 2 && hdChannel <= 4 ? hdChannel : 0;
        m.signalKind = wx ? 'WX' : hdChannel ? 'HD' : m.bandLabel;
        m.callsign = typeof station.callsign === 'string' ? station.callsign : '';
        m.locationPrimary = stationLocation(station, area);
        m.formatPrimary = format(station);
        m.formatEnglish = english(m.formatPrimary,station.format_english);
        if (reception && typeof reception.whitenoise === 'number' && isFinite(reception.whitenoise)) {
            // The supported player helper returns a digit string, not a number.
            // Accept only the defined 0–5 values so null/invalid results do not
            // accidentally become zero through Number(null).
            var rawBars = safeCall('calculateReception',[reception.whitenoise]);
            var bars = typeof rawBars === 'number' ? rawBars :
                (typeof rawBars === 'string' && /^[0-5]$/.test(rawBars) ? Number(rawBars) : NaN);
            if (isFinite(bars) && bars >= 0 && bars <= 5) m.signalLevel = Math.floor(bars);
        }
        var display = safeCall('getRadioOverlayMetadata');
        if (display && display.game === game) {
            m.localizedName = text(display.stationDisplayName);
            // Legacy stations can play without a numeric reception reading. Keep their live title.
            m.songTitle = text(display.songTitle);
            // Session counters restart when the player page reloads. The bridge ID keeps them distinct.
            m.playbackSession = bridgeSession + ':' + text(display.playbackSession);
            if (game === 'ets2') m.locationLocalized = text(display.locationText);
            // main.js uses zero as a placeholder when no reception reading is available.
            var rawLevel = display.noSignal === true ? null : display.signal;
            var level = typeof rawLevel === 'number' ? rawLevel :
                (typeof rawLevel === 'string' && /^[0-5]$/.test(rawLevel) ? Number(rawLevel) : NaN);
            if (isFinite(level) && level >= 0 && level <= 5 && Math.floor(level) === level) m.signalLevel = level;
        }
        return m;
    }

    function baseUrl() {
        try {
            var url=new URL(typeof root.g_api==='string' && root.g_api ? root.g_api : '/',root.location.href);
            // The injected token is bound to this server; never send it to a remote API.
            if(url.origin!==root.location.origin) return null;
            return url.origin;
        } catch(e) { return null; }
    }
    var refreshingSession=false;
    function refreshSession() {
        if(refreshingSession)return;
        var base=baseUrl();if(!base)return;
        refreshingSession=true;
        var xhr=new XMLHttpRequest();xhr.open('GET',base+'/overlay-design-v1/session',true);xhr.timeout=2500;
        xhr.setRequestHeader('X-LocalRadio-Overlay-Handshake','1');
        xhr.onloadend=function(){
            refreshingSession=false;
            if(xhr.status===200){try{var state=JSON.parse(xhr.responseText);if(typeof state.token==='string' && /^[a-f0-9]{32}$/.test(state.token)){root.__localRadioOverlayToken=state.token;last='';}}catch(e){}}
        };
        xhr.send();
    }
    function send(m) {
        if(busy) { pending=m; return; }
        var base=baseUrl(); if(!base) return;
        if(m.stationSelection<=acknowledgedStationSelection)delete m.stationSelection;
        var xhr=new XMLHttpRequest();busy=true;m.sequence=++sequence;
        xhr.open('POST',base+'/overlay-design-v1/state',true);xhr.timeout=2500;
        xhr.setRequestHeader('Content-Type','application/json');xhr.setRequestHeader('X-LocalRadio-Overlay',root.__localRadioOverlayToken || '');
        xhr.onloadend=function(){
            busy=false;
            // Retry an unacknowledged tune with the same revision, even if the stream state changes.
            if(xhr.status>=200 && xhr.status<300){
                if(m.stationSelection)acknowledgedStationSelection=Math.max(acknowledgedStationSelection,m.stationSelection);
            }else last='';
            if(xhr.status===403)refreshSession();
            if(pending){var next=pending;pending=null;send(next);}
        };
        xhr.send(JSON.stringify(m));
    }
    function tick() {
        if(!displayFormats)loadDisplayCatalog();
        installStarOnlyFavouriteFeedback();
        warmLogos();
        var m=getState();if(!m)return;
        var sig=JSON.stringify(m), now=Date.now();
        if(sig!==last || now-sentAt>=1000){last=sig;sentAt=now;send(m);}
    }
    root.LocalRadioOverlayDesign={version:'2.0.0',getState:getState,nonLatin:nonLatin,country:country,tick:tick};
    if(root.__localRadioOverlayTest){root.LocalRadioOverlayDesign.testFormat=format;root.LocalRadioOverlayDesign.testCatalog=function(){return displayFormats?displayFormats.getCatalog():null;};root.LocalRadioOverlayDesign.testLoadFormats=loadDisplayCatalog;root.LocalRadioOverlayDesign.testStationFrequency=stationFrequency;root.LocalRadioOverlayDesign.testLogoUrl=logoUrl;root.LocalRadioOverlayDesign.testWarmLogos=warmLogos;}
    installStarOnlyFavouriteFeedback();
    root.addEventListener('localradio:metadata',tick);
    if(!root.__localRadioOverlayTest) { loadDisplayCatalog();root.setInterval(tick,100);tick(); }
})(window);
