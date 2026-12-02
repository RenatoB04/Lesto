{{/*
Return the chart name, allowing a shorter user-supplied override.
*/}}
{{- define "lesto.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{/*
Return a release-qualified name that fits Kubernetes naming limits.
*/}}
{{- define "lesto.fullname" -}}
{{- if .Values.fullnameOverride -}}
{{- .Values.fullnameOverride | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- $name := default .Chart.Name .Values.nameOverride -}}
{{- if contains $name .Release.Name -}}
{{- .Release.Name | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- printf "%s-%s" .Release.Name $name | trunc 63 | trimSuffix "-" -}}
{{- end -}}
{{- end -}}
{{- end -}}

{{/*
Labels used to select resources for one component. The component label is
required so automation can discover the matching workloads.
*/}}
{{- define "lesto.selectorLabels" -}}
app.kubernetes.io/name: {{ include "lesto.name" .root }}
app.kubernetes.io/instance: {{ .root.Release.Name }}
app.kubernetes.io/component: {{ required "component is required when generating Lesto labels" .component | quote }}
{{- end -}}

{{/*
Standard Kubernetes recommended labels plus the component-specific selector labels.
*/}}
{{- define "lesto.labels" -}}
helm.sh/chart: {{ printf "%s-%s" .root.Chart.Name .root.Chart.Version | replace "+" "_" | trunc 63 | trimSuffix "-" }}
{{ include "lesto.selectorLabels" . }}
app.kubernetes.io/version: {{ .root.Chart.AppVersion | quote }}
app.kubernetes.io/managed-by: {{ .root.Release.Service }}
{{- end -}}

{{/*
Short form for templates that need the full recommended label set.
Pass a dict containing "root" (the Helm context) and "component".
*/}}
{{- define "lesto.componentLabels" -}}
{{ include "lesto.labels" . }}
{{- end -}}

{{/*
Name of a component's Service/workload: <fullname>-<component>.
Pass a dict containing "root" (the Helm context) and "component".
*/}}
{{- define "lesto.componentName" -}}
{{- printf "%s-%s" (include "lesto.fullname" .root) (required "component is required" .component) -}}
{{- end -}}

{{/*
In-cluster HTTP URL of a component (all application services listen on 8080).
*/}}
{{- define "lesto.serviceUrl" -}}
{{- printf "http://%s:8080" (include "lesto.componentName" .) -}}
{{- end -}}
