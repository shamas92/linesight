# SECOM dataset (real data)

`secom.data` and `secom_labels.data` are the UCI SECOM dataset:
real semiconductor manufacturing sensor measurements with pass/fail
labels, donated by Michael McCann and Adrian Johnston.

McCann, M. & Johnston, A. (2008). SECOM [Dataset]. UCI Machine
Learning Repository. DOI 10.24432/C54305. Licensed CC BY 4.0.
Source: https://archive.ics.uci.edu/dataset/179/secom

Regenerate the dashboard summary with:

    cd services/analytics
    python -m linesight_analytics secom \
        --data data/secom.data --labels data/secom_labels.data \
        --output ../../apps/api/Data/Secom/secom-summary.json
