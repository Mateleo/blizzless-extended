# First file: requested scenario names. Remaining files: raw HeadlessPlay logs.
NR == FNR { if (NF) wanted[$1]++; next }
$2 == "===" && $3 == "scenario" { started[$4]++ }
$2 == "scenario" && ($4 == "passed" || $4 == "failed") && $5 == "in" { finished[$3]++ }

END {
    for (name in wanted) {
        if (!started[name]) print "Never ran:", name
        else if (!finished[name]) print "Did not finish:", name
        else if (wanted[name] == 1 && started[name] == 1 && finished[name] == 1) continue
        else print "Duplicate scenario:", name
        bad = 1
    }
    for (name in started)
        if (!(name in wanted)) { print "Unexpected scenario:", name; bad = 1 }
    for (name in finished)
        if (!(name in started)) { print "Unexpected result:", name; bad = 1 }
    exit bad
}
