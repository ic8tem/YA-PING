// YA-PING - porting in C# di config_str_exc.h e config_rpt_msk40.h di MSHV (Hrisimir Hristov LZ2HV, GPLv3),
// dalla copia con le modifiche IC8TEM in NBMODES-IC8TEM. Licenza GNU GPL v3 o successiva.
namespace YAPING.Dsp.Msk144
{
    internal static class MskTables
    {
        public const int NSEC = 86;     // ARRL Field Day
        public static readonly string[] csec_77 = { "AB ","AK ","AL ","AR ","AZ ","BC ","CO ","CT ","DE ","EB ", "EMA","ENY","EPA","EWA","GA ","GH ","IA ","ID ","IL ","IN ", "KS ","KY ","LA ","LAX","NS ","MB ","MDC","ME ","MI ","MN ", "MO ","MS ","MT ","NC ","ND ","NE ","NFL","NH ","NL ","NLI", "NM ","NNJ","NNY","TER","NTX","NV ","OH ","OK ","ONE","ONN", "ONS","OR ","ORG","PAC","PR ","QC ","RI ","SB ","SC ","SCV", "SD ","SDG","SF ","SFL","SJV","SK ","SNJ","STX","SV ","TN ", "UT ","VA ","VI ","VT ","WCF","WI ","WMA","WNY","WPA","WTX", "WV ","WWA","WY ","DX ","PE ","NB " };
        public const int NUSCAN = 171;  // ARRL RTTY
        public static readonly string[] cmult_77 = { "AL ","AK ","AZ ","AR ","CA ","CO ","CT ","DE ","FL ","GA ", "HI ","ID ","IL ","IN ","IA ","KS ","KY ","LA ","ME ","MD ", "MA ","MI ","MN ","MS ","MO ","MT ","NE ","NV ","NH ","NJ ", "NM ","NY ","NC ","ND ","OH ","OK ","OR ","PA ","RI ","SC ", "SD ","TN ","TX ","UT ","VT ","VA ","WA ","WV ","WI ","WY ", "NB ","NS ","QC ","ON ","MB ","SK ","AB ","BC ","NWT","NF ", "LB ","NU ","YT ","PEI","DC ","DR ","FR ","GD ","GR ","OV ", "ZH ","ZL ","X01","X02","X03","X04","X05","X06","X07","X08", "X09","X10","X11","X12","X13","X14","X15","X16","X17","X18", "X19","X20","X21","X22","X23","X24","X25","X26","X27","X28", "X29","X30","X31","X32","X33","X34","X35","X36","X37","X38", "X39","X40","X41","X42","X43","X44","X45","X46","X47","X48", "X49","X50","X51","X52","X53","X54","X55","X56","X57","X58", "X59","X60","X61","X62","X63","X64","X65","X66","X67","X68", "X69","X70","X71","X72","X73","X74","X75","X76","X77","X78", "X79","X80","X81","X82","X83","X84","X85","X86","X87","X88", "X89","X90","X91","X92","X93","X94","X95","X96","X97","X98", "X99" };

        // sincronismi
        public static readonly int[] s8ms = { 0, 1, 0, 0, 1, 1, 1, 0 };
        public static readonly int[] s8 = { 0, 1, 1, 1, 0, 0, 1, 0 };
        public static readonly int[] s8r = { 1, 0, 1, 1, 0, 0, 0, 1 };

        // rapporti dei messaggi brevi MSK40
        public static readonly string[] rpt_msk40 = { "-03 ", "+00 ", "+03 ", "+06 ", "+10 ", "+13 ", "+16 ",
                                                      "R-03", "R+00", "R+03", "R+06", "R+10", "R+13", "R+16", "RRR ", "73  " };
    }
}
