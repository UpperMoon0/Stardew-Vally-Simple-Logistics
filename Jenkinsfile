pipeline {
    agent { label 'ci-role-general && ci-windows-native && on-prem-1-windows-ci' }
    options {
        skipDefaultCheckout(true)
        disableConcurrentBuilds()
        timeout(time: 30, unit: 'MINUTES')
    }
    stages {
        stage('Build and test') {
            steps {
                deleteDir()
                checkout scm
                powershell '.\\ci\\build.ps1'
                archiveArtifacts artifacts: 'release-output/*.zip', fingerprint: true
            }
        }
    }
}
