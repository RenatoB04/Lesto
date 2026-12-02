{{/*
Deployment for one Lesto component.
Params (dict): root, component, values, waitForPostgres (bool), sharedSecret (bool),
extraEnvFrom (list), extraEnv (list), serviceAccountName (string),
extraChecksums (dict: annotation name -> template path under the chart). All but
root/component/values are optional.
*/}}
{{- define "lesto.deployment" -}}
{{- $root := .root -}}
{{- $name := include "lesto.componentName" . -}}
{{- $fullname := include "lesto.fullname" $root -}}
{{- $v := .values -}}
{{- $extraEnv := .extraEnv | default list -}}
{{- $extraEnvFrom := .extraEnvFrom | default list -}}
{{- $userEnv := $v.env | default dict -}}
apiVersion: apps/v1
kind: Deployment
metadata:
  name: {{ $name }}
  labels:
    {{- include "lesto.componentLabels" . | nindent 4 }}
spec:
  replicas: {{ $v.replicaCount }}
  selector:
    matchLabels:
      {{- include "lesto.selectorLabels" . | nindent 6 }}
  template:
    metadata:
      labels:
        {{- include "lesto.componentLabels" . | nindent 8 }}
      annotations:
        checksum/config: {{ include (print $root.Template.BasePath "/configmap.yaml") $root | sha256sum }}
        checksum/secret: {{ include (print $root.Template.BasePath "/secret.yaml") $root | sha256sum }}
        {{- range $ann, $tpl := (.extraChecksums | default dict) }}
        {{ $ann }}: {{ include (print $root.Template.BasePath "/" $tpl) $root | sha256sum }}
        {{- end }}
    spec:
      {{- if .serviceAccountName }}
      serviceAccountName: {{ .serviceAccountName }}
      {{- end }}
      {{- if .waitForPostgres }}
      initContainers:
        - name: wait-for-postgres
          image: "{{ $root.Values.postgres.image.repository }}:{{ $root.Values.postgres.image.tag }}"
          imagePullPolicy: {{ $root.Values.postgres.image.pullPolicy }}
          command:
            - sh
            - -c
            - 'until pg_isready -h {{ $fullname }}-postgres -p 5432; do sleep 2; done'
      {{- end }}
      containers:
        - name: {{ .component }}
          image: "{{ $v.image.repository }}:{{ $v.image.tag }}"
          imagePullPolicy: {{ $v.image.pullPolicy }}
          ports:
            - name: http
              containerPort: 8080
          envFrom:
            - configMapRef:
                name: {{ $fullname }}-config
            {{- if .sharedSecret }}
            - secretRef:
                name: {{ $fullname }}-secret
            {{- end }}
            {{- with $extraEnvFrom }}
            {{- toYaml . | nindent 12 }}
            {{- end }}
          {{- if or (not .sharedSecret) $extraEnv $userEnv }}
          env:
            {{- if not .sharedSecret }}
            - name: JWT_SECRET
              valueFrom:
                secretKeyRef:
                  name: {{ $fullname }}-secret
                  key: JWT_SECRET
            {{- end }}
            {{- with $extraEnv }}
            {{- toYaml . | nindent 12 }}
            {{- end }}
            {{- range $k, $val := $userEnv }}
            - name: {{ $k }}
              value: {{ $val | toString | quote }}
            {{- end }}
          {{- end }}
          livenessProbe:
            httpGet:
              path: /health/live
              port: http
            initialDelaySeconds: 20
            periodSeconds: 10
            timeoutSeconds: 5
            failureThreshold: 6
          readinessProbe:
            httpGet:
              path: /health/ready
              port: http
            initialDelaySeconds: 10
            periodSeconds: 10
            timeoutSeconds: 5
            failureThreshold: 3
          resources:
            {{- toYaml $v.resources | nindent 12 }}
{{- end -}}

{{/*
Service for one Lesto component. Params (dict): root, component, values.
*/}}
{{- define "lesto.service" -}}
{{- $v := .values -}}
apiVersion: v1
kind: Service
metadata:
  name: {{ include "lesto.componentName" . }}
  labels:
    {{- include "lesto.componentLabels" . | nindent 4 }}
spec:
  type: {{ $v.service.type }}
  ports:
    - name: http
      port: {{ $v.service.port }}
      targetPort: http
      {{- if and (eq $v.service.type "NodePort") $v.service.nodePort }}
      nodePort: {{ $v.service.nodePort }}
      {{- end }}
  selector:
    {{- include "lesto.selectorLabels" . | nindent 4 }}
{{- end -}}
